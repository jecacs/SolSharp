using System.Text.Json;
using System.Threading.Channels;
using FluentAssertions;
using NUnit.Framework;
using SolSharp.Core.Constants;
using SolSharp.Core.Primitives;
using SolSharp.Rpc.Models;
using SolSharp.Rpc.Protocol;
using SolSharp.Rpc.Streaming;

namespace SolSharp.Rpc.Tests.Streaming;

public static class SolanaWsClientDataSliceTests
{
    private static readonly PublicKey TokenProgram = PublicKey.Parse(SolanaProgramIds.TokenProgram);

    private static Task<ChannelReader<RpcContextValue<RpcAccountInfo>>> SubscribeAccount(
        SolanaWsClient client, DataSlice? slice) => client.SubscribeAccountWithOptionsAsync(
        TokenProgram, new() { Encoding = RpcAccountEncoding.Base64, Commitment = Commitment.Confirmed, DataSlice = slice });

    private static Task<ChannelReader<RpcContextValue<RpcProgramAccount>>> SubscribeProgram(
        SolanaWsClient client, DataSlice? slice) => client.SubscribeProgramWithOptionsAsync(
        TokenProgram,
        new()
        {
            Encoding = RpcAccountEncoding.Base64,
            Commitment = Commitment.Confirmed,
            DataSlice = slice,
            Filters = [AccountFilter.DataSize(4)]
        });

    private static string Notification(bool program, int subscription, string data)
    {
        var account = $$"""{"lamports":7,"owner":"TokenkegQfeZyiNwAJbNbGKPFXCWuBvf9Ss623VQ5DA","executable":false,"rentEpoch":0,"space":4,"data":["{{data}}","base64"]}""";
        var value = program ? $$"""{"pubkey":"11111111111111111111111111111111","account":{{account}}}""" : account;
        var method = program ? "programNotification" : "accountNotification";
        return $$$$"""{"jsonrpc":"2.0","method":"{{{{method}}}}","params":{"subscription":{{{{subscription}}}},"result":{"context":{"slot":91},"value":{{{{value}}}}}}}""";
    }

    private static void Acknowledge(FakeWebSocketConnection connection, string request, int subscription)
    {
        using var document = JsonDocument.Parse(request);
        var id = document.RootElement.GetProperty("id").GetInt32();
        connection.PushFromServer($$"""{"jsonrpc":"2.0","id":{{id}},"result":{{subscription}}}""");
    }

    private static async Task<string> RequestAsync(FakeWebSocketConnection connection, int index = 0)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        while (connection.SentCount <= index)
            await Task.Delay(1, deadline.Token);

        return connection.SentSnapshot()[index];
    }

    private static async Task AssertWireAndDeliveryAsync<T>(
        Func<SolanaWsClient, DataSlice?, Task<ChannelReader<T>>> subscribe,
        Func<T, RpcAccountInfo> account,
        bool program,
        ulong offset,
        ulong length,
        string payload)
    {
        // Arrange
        var connection = new FakeWebSocketConnection();
        await using var client = new SolanaWsClient(connection);
        await client.ConnectAsync(new("wss://localhost"));

        // Act
        var subscription = subscribe(client, new(offset, length));
        var request = await RequestAsync(connection);
        Acknowledge(connection, request, 41);
        var reader = await subscription;
        connection.PushFromServer(Notification(program, 41, payload));
        var notification = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));

        // Assert
        using var document = JsonDocument.Parse(request);
        var config = document.RootElement.GetProperty("params")[1];
        config.GetProperty("dataSlice").GetProperty("offset").GetUInt64().Should().Be(offset);
        config.GetProperty("dataSlice").GetProperty("length").GetUInt64().Should().Be(length);
        config.GetProperty("encoding").GetString().Should().Be("base64");
        config.GetProperty("commitment").GetString().Should().Be("confirmed");
        if (program)
            config.GetProperty("filters")[0].GetProperty("dataSize").GetUInt64().Should().Be(4);

        account(notification).Data.Should().BeOfType<RpcAccountData.Encoded>()
            .Which.EncodedData.Should().Be(payload);
        account(notification).Space.Should().Be(4);
    }

    private static async Task AssertCoalescingAndReplayAsync<T>(
        Func<SolanaWsClient, DataSlice?, Task<ChannelReader<T>>> subscribe,
        Func<T, RpcAccountInfo> account,
        bool program)
    {
        // Arrange
        var first = new FakeWebSocketConnection();
        var second = new FakeWebSocketConnection();
        var connections = new Queue<FakeWebSocketConnection>([first, second]);
        await using var client = new SolanaWsClient(connections.Dequeue, new()
        {
            ReconnectInitialDelay = TimeSpan.FromMilliseconds(1),
            ReconnectMaxDelay = TimeSpan.FromMilliseconds(1)
        });
        await client.ConnectAsync(new("wss://localhost"));

        // Act
        var emptyA = subscribe(client, new(1, 0));
        var emptyB = subscribe(client, new(ulong.MaxValue, 0));
        var initial = await RequestAsync(first);
        Acknowledge(first, initial, 41);
        var readerA = await emptyA;
        var readerB = await emptyB;
        var readerC = await subscribe(client, new(2, 0));
        var omitted = subscribe(client, null);
        Acknowledge(first, await RequestAsync(first, 1), 42);
        var omittedReader = await omitted;
        var different = subscribe(client, new(1, 1));
        Acknowledge(first, await RequestAsync(first, 2), 43);
        var differentReader = await different;
        var duplicateReader = await subscribe(client, new(1, 1));
        var longer = subscribe(client, new(1, 2));
        Acknowledge(first, await RequestAsync(first, 3), 44);
        var longerReader = await longer;
        var otherOffset = subscribe(client, new(2, 1));
        Acknowledge(first, await RequestAsync(first, 4), 45);
        var otherOffsetReader = await otherOffset;
        first.Drop();

        // Assert
        first.SentCount.Should().Be(5);
        using var omittedRequest = JsonDocument.Parse(first.SentSnapshot()[1]);
        omittedRequest.RootElement.GetProperty("params")[1].TryGetProperty("dataSlice", out _).Should().BeFalse();
        for (var index = 0; index < 5; index++)
        {
            var replay = await RequestAsync(second, index);
            using var expected = JsonDocument.Parse(first.SentSnapshot()[index]);
            using var actual = JsonDocument.Parse(replay);
            actual.RootElement.GetProperty("params").GetRawText().Should()
                .Be(expected.RootElement.GetProperty("params").GetRawText());
            Acknowledge(second, replay, 51 + index);
        }

        second.PushFromServer(Notification(program, 51, string.Empty));
        foreach (var reader in new[] { readerA, readerB, readerC })
        {
            var message = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
            account(message).Data.Should().BeOfType<RpcAccountData.Encoded>().Which.EncodedData.Should().BeEmpty();
        }

        second.PushFromServer(Notification(program, 52, "AQIDBA=="));
        second.PushFromServer(Notification(program, 53, "Ag=="));
        second.PushFromServer(Notification(program, 54, "AgM="));
        second.PushFromServer(Notification(program, 55, "Aw=="));
        account(await omittedReader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2))).Data
            .Should().BeOfType<RpcAccountData.Encoded>().Which.EncodedData.Should().Be("AQIDBA==");
        account(await differentReader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2))).Data
            .Should().BeOfType<RpcAccountData.Encoded>().Which.EncodedData.Should().Be("Ag==");
        account(await duplicateReader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2))).Data
            .Should().BeOfType<RpcAccountData.Encoded>().Which.EncodedData.Should().Be("Ag==");
        account(await longerReader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2))).Data
            .Should().BeOfType<RpcAccountData.Encoded>().Which.EncodedData.Should().Be("AgM=");
        account(await otherOffsetReader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2))).Data
            .Should().BeOfType<RpcAccountData.Encoded>().Which.EncodedData.Should().Be("Aw==");
        second.SentCount.Should().Be(5);
    }

    private static async Task AssertParsedBranchAsync<T>(
        Func<SolanaWsClient, Task<ChannelReader<T>>> subscribe,
        Func<T, RpcAccountInfo> account,
        bool program)
    {
        // Arrange
        var connection = new FakeWebSocketConnection();
        await using var client = new SolanaWsClient(connection);
        await client.ConnectAsync(new("wss://localhost"));
        var subscription = subscribe(client);
        Acknowledge(connection, await RequestAsync(connection), 41);
        var reader = await subscription;
        var notification = Notification(program, 41, string.Empty).Replace(
            "[\"\",\"base64\"]",
            """{"program":"spl-token","parsed":{"type":"account","info":{"state":"initialized"}},"space":165}""",
            StringComparison.Ordinal);

        // Act
        connection.PushFromServer(notification);
        var parsed = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));

        // Assert
        account(parsed).Data.Should().BeOfType<RpcAccountData.Parsed>().Which.Space.Should().Be(165);
    }

    private static async Task AssertJsonParsedFallbackAsync<T>(
        Func<SolanaWsClient, Task<ChannelReader<T>>> subscribe,
        Func<T, RpcAccountInfo> account,
        bool program)
    {
        // Arrange
        var connection = new FakeWebSocketConnection();
        await using var client = new SolanaWsClient(connection);
        await client.ConnectAsync(new("wss://localhost"));
        var subscription = subscribe(client);
        Acknowledge(connection, await RequestAsync(connection), 41);
        var reader = await subscription;
        var notification = Notification(program, 41, "Ag==").Replace(
            SolanaProgramIds.TokenProgram, SolanaProgramIds.SystemProgram, StringComparison.Ordinal);

        // Act
        connection.PushFromServer(notification);
        var fallback = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));

        // Assert
        account(fallback).Data.Should().BeOfType<RpcAccountData.Encoded>().Which.EncodedData.Should().Be("Ag==");
    }

    [TestFixture]
    public sealed class SubscribeAccountWithOptionsAsync
    {
        [TestCase(2ul, 2ul, "AwQ=")]
        [TestCase(1ul, 0ul, "")]
        [TestCase(ulong.MaxValue, 1ul, "")]
        [TestCase(0ul, ulong.MaxValue, "AQIDBA==")]
        public Task Slice_SerializesExactlyAndPreservesNotification(ulong offset, ulong length, string payload)
            => AssertWireAndDeliveryAsync(
                SubscribeAccount, static message => message.Value!, false, offset, length, payload);

        [Test]
        public Task ZeroLengthOffsetsCoalesce_WhileOmittedAndNonemptySlicesReplaySeparately()
            => AssertCoalescingAndReplayAsync(
                SubscribeAccount, static message => message.Value!, false);

        [Test]
        public Task JsonParsed_PreservesUnslicedParsedTokenData()
            => AssertParsedBranchAsync(
                static client => client.SubscribeAccountWithOptionsAsync(
                    TokenProgram, new() { Encoding = RpcAccountEncoding.JsonParsed, DataSlice = new(1, 1) }),
                static message => message.Value!,
                false);

        [Test]
        public Task JsonParsed_OtherOwnerPreservesSlicedBinaryFallback()
            => AssertJsonParsedFallbackAsync(
                static client => client.SubscribeAccountWithOptionsAsync(
                    TokenProgram, new() { Encoding = RpcAccountEncoding.JsonParsed, DataSlice = new(1, 1) }),
                static message => message.Value!,
                false);
    }

    [TestFixture]
    public sealed class SubscribeProgramWithOptionsAsync
    {
        [TestCase(2ul, 2ul, "AwQ=")]
        [TestCase(1ul, 0ul, "")]
        [TestCase(ulong.MaxValue, 1ul, "")]
        [TestCase(0ul, ulong.MaxValue, "AQIDBA==")]
        public Task Slice_SerializesExactlyAndPreservesNotification(ulong offset, ulong length, string payload)
            => AssertWireAndDeliveryAsync(
                SubscribeProgram, static message => message.Value!.Account, true, offset, length, payload);

        [Test]
        public Task ZeroLengthOffsetsCoalesce_WhileOmittedAndNonemptySlicesReplaySeparately()
            => AssertCoalescingAndReplayAsync(
                SubscribeProgram, static message => message.Value!.Account, true);

        [Test]
        public Task JsonParsed_PreservesUnslicedParsedTokenData()
            => AssertParsedBranchAsync(
                static client => client.SubscribeProgramWithOptionsAsync(
                    TokenProgram, new() { Encoding = RpcAccountEncoding.JsonParsed, DataSlice = new(1, 1) }),
                static message => message.Value!.Account,
                true);

        [Test]
        public Task JsonParsed_OtherProgramPreservesSlicedBinaryFallback()
            => AssertJsonParsedFallbackAsync(
                static client => client.SubscribeProgramWithOptionsAsync(
                    PublicKey.Parse(SolanaProgramIds.SystemProgram),
                    new() { Encoding = RpcAccountEncoding.JsonParsed, DataSlice = new(1, 1) }),
                static message => message.Value!.Account,
                true);
    }
}
