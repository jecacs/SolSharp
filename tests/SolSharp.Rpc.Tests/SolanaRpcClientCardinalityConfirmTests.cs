using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SolSharp.Rpc.Models;

namespace SolSharp.Rpc.Tests;

public static class SolanaRpcClientCardinalityConfirmTests
{
    private static Task<IReadOnlyList<SignatureStatus?>> ReadStatusesAsync(
        SolanaRpcClient client, IReadOnlyList<string> signatures, bool withOptions) =>
        withOptions
            ? client.GetSignatureStatusesWithOptionsAsync(signatures, new())
            : client.GetSignatureStatusesAsync(signatures);

    [TestFixture]
    public sealed class GetSignatureStatusesAsync
    {
        [TestCase(false, 1, 0)]
        [TestCase(false, 1, 2)]
        [TestCase(false, 2, 1)]
        [TestCase(false, 0, 1)]
        [TestCase(true, 1, 0)]
        [TestCase(true, 1, 2)]
        [TestCase(true, 2, 1)]
        [TestCase(true, 0, 1)]
        public async Task ResponseCountDiffersFromRequest_ThrowsJsonException(bool withOptions, int signatureCount, int statusCount)
        {
            // Arrange
            var statuses = string.Join(',', Enumerable.Repeat("null", statusCount));
            var handler = new MutationHandler(static () => { }, $"[{statuses}]");
            var client = new SolanaRpcClient(new(handler) { BaseAddress = new("http://localhost") });
            var signatures = Enumerable.Repeat("Sig111", signatureCount).ToArray();

            // Act
            var act = () => ReadStatusesAsync(client, signatures, withOptions);

            // Assert
            await act.Should().ThrowAsync<JsonException>();
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public async Task CallerChangesList_ValidResponseUsesSentSnapshot(bool withOptions, bool shrink)
        {
            // Arrange
            var signatures = new List<string> { "Sig111" };
            var handler = new MutationHandler(() => Mutate(signatures, shrink), "[null]");
            var client = new SolanaRpcClient(new(handler) { BaseAddress = new("http://localhost") });

            // Act
            var statuses = await ReadStatusesAsync(client, signatures, withOptions);

            // Assert
            statuses.Should().ContainSingle().Which.Should().BeNull();
            signatures.Should().HaveCount(shrink ? 0 : 2);
            using var request = JsonDocument.Parse(handler.CapturedRequestBody!);
            request.RootElement.GetProperty("params")[0].GetArrayLength().Should().Be(1);
            request.RootElement.GetProperty("params")[0][0].GetString().Should().Be("Sig111");
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public async Task CallerChangesList_ResponseMatchingMutatedCountStillFails(bool withOptions, bool shrink)
        {
            // Arrange
            var signatures = new List<string> { "Sig111" };
            var handler = new MutationHandler(() => Mutate(signatures, shrink), shrink ? "[]" : "[null,null]");
            var client = new SolanaRpcClient(new(handler) { BaseAddress = new("http://localhost") });

            // Act
            var act = () => ReadStatusesAsync(client, signatures, withOptions);

            // Assert
            await act.Should().ThrowAsync<JsonException>();
            signatures.Should().HaveCount(shrink ? 0 : 2);
        }

        private static void Mutate(List<string> signatures, bool shrink)
        {
            if (shrink)
                signatures.Clear();
            else
                signatures.Add("Sig222");
        }
    }

    private sealed class MutationHandler(Action mutate, string statuses) : HttpMessageHandler
    {
        public string? CapturedRequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CapturedRequestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            using var document = JsonDocument.Parse(CapturedRequestBody);
            var id = document.RootElement.GetProperty("id").GetInt32();
            mutate();
            var json = $$$"""{"jsonrpc":"2.0","id":{{{id}}},"result":{"context":{"slot":1},"value":{{{statuses}}}}}""";
            return new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }
}
