using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SolSharp.Core.Primitives;
using SolSharp.Rpc.Models;
using SolSharp.Rpc.Models.Parsed;
using SolSharp.Rpc.Protocol;

namespace SolSharp.Rpc.Tests;

public static class SolanaRpcClientStableHttpParityTests
{
    private const string Identity = "11111111111111111111111111111111";
    private const string VoteAccount = "Vote111111111111111111111111111111111111111";
    private const string BlsKey = "111111111111111111111111111111111111111111111111";
    private const string Validator = """{"rank":65535,"votePubkey":"Vote111111111111111111111111111111111111111","nodePubkey":"11111111111111111111111111111111","blsPubkeyCompressed":"111111111111111111111111111111111111111111111111","stake":18446744073709551615}""";
    private const string Metadata = """ "err":null,"status":{"Ok":null},"fee":5000,"preBalances":[],"postBalances":[]""";

    private static (SolanaRpcClient Client, FakeHttpMessageHandler Handler) Make(string result)
    {
        var handler = new FakeHttpMessageHandler($$$"""{"jsonrpc":"2.0","result":{{{result}}},"id":1}""");
        return (new(new(handler) { BaseAddress = new("http://localhost") }), handler);
    }

    private static (SolanaRpcClient Client, FakeHttpMessageHandler Handler) Simulation(string members)
        => Make($$$"""{"context":{"slot":42},"value":{"err":null,{{{members}}}}}""");

    [TestFixture]
    public sealed class GetVatActiveSetRankMapAsync
    {
        [Test]
        public async Task DefaultOptions_SendSlotAndEmptyConfig_AndPreserveUnavailableEpochContext()
        {
            // Arrange
            var (client, handler) = Make("""{"context":{"slot":42,"apiVersion":"4.5.0"},"value":null}""");

            // Act
            var result = await client.GetVatActiveSetRankMapAsync(ulong.MaxValue);

            // Assert
            result.Context.Slot.Should().Be(42);
            result.Context.ApiVersion.Should().Be("4.5.0");
            result.Value.Should().BeNull();
            handler.CapturedRequestBody.Should().Be(
                """{"jsonrpc":"2.0","id":1,"method":"getVatActiveSetRankMap","params":[18446744073709551615,{}]}""");
        }

        [Test]
        public async Task IdentityAndMinimumContextSlot_SendExactConfig_AndPreserveUnfilteredTotalStake()
        {
            // Arrange
            var (client, handler) = Make("""{"context":{"slot":18446744073709551615},"value":{"epoch":7,"totalStake":18446744073709551615,"validators":[]}}""");

            // Act
            var result = await client.GetVatActiveSetRankMapAsync(8, new()
            {
                Identity = PublicKey.Parse(Identity),
                MinContextSlot = ulong.MaxValue
            });

            // Assert
            result.Value.Should().NotBeNull();
            result.Value!.Epoch.Should().Be(7);
            result.Value.TotalStake.Should().Be(ulong.MaxValue);
            result.Value.Validators.Should().BeEmpty();
            handler.CapturedRequestBody.Should().Be(
                """{"jsonrpc":"2.0","id":1,"method":"getVatActiveSetRankMap","params":[8,{"identity":"11111111111111111111111111111111","minContextSlot":18446744073709551615}]}""");
        }

        [Test]
        public async Task FullMap_PreservesRankStakeAddressesAndCompressedKey()
        {
            // Arrange
            var (client, _) = Make($$$"""{"context":{"slot":42},"value":{"epoch":18446744073709551615,"totalStake":18446744073709551615,"validators":[{{{Validator}}}]}}""");

            // Act
            var result = await client.GetVatActiveSetRankMapAsync(8);

            // Assert
            var validator = result.Value!.Validators.Should().ContainSingle().Subject;
            result.Value.Epoch.Should().Be(ulong.MaxValue);
            validator.Rank.Should().Be(ushort.MaxValue);
            validator.Stake.Should().Be(ulong.MaxValue);
            validator.VotePublicKey.Should().Be(PublicKey.Parse(VoteAccount));
            validator.NodePublicKey.Should().Be(PublicKey.Parse(Identity));
            validator.BlsPublicKeyCompressed.Should().Be(BlsKey);
        }

        [TestCase("null")]
        [TestCase("{}")]
        [TestCase("""{"context":null,"value":null}""")]
        [TestCase("""{"context":{},"value":null}""")]
        [TestCase("""{"context":{"slot":42}}""")]
        [TestCase("""{"context":{"slot":42},"value":{}}""")]
        [TestCase("""{"context":{"slot":42},"value":{"totalStake":1,"validators":[]}}""")]
        [TestCase("""{"context":{"slot":42},"value":{"epoch":0,"validators":[]}}""")]
        [TestCase("""{"context":{"slot":42},"value":{"epoch":0,"totalStake":1}}""")]
        [TestCase("""{"context":{"slot":42},"value":{"epoch":-1,"totalStake":1,"validators":[]}}""")]
        [TestCase("""{"context":{"slot":42},"value":{"epoch":0,"totalStake":-1,"validators":[]}}""")]
        [TestCase("""{"context":{"slot":42},"value":{"epoch":0,"totalStake":18446744073709551616,"validators":[]}}""")]
        [TestCase("""{"context":{"slot":42},"value":{"epoch":0,"totalStake":0,"validators":[]}}""")]
        [TestCase("""{"context":{"slot":42},"value":{"epoch":0,"totalStake":1,"validators":null}}""")]
        [TestCase("""{"context":{"slot":42},"value":{"epoch":0,"totalStake":1,"validators":[null]}}""")]
        public async Task MalformedContextOrMap_ThrowsJsonException(string result)
        {
            // Arrange
            var (client, _) = Make(result);

            // Act
            var act = () => client.GetVatActiveSetRankMapAsync(8);

            // Assert
            await act.Should().ThrowAsync<JsonException>();
        }

        [TestCase("rank", "-1")]
        [TestCase("rank", "65536")]
        [TestCase("rank", "1.5")]
        [TestCase("stake", "0")]
        [TestCase("stake", "-1")]
        [TestCase("stake", "18446744073709551616")]
        [TestCase("votePubkey", "null")]
        [TestCase("nodePubkey", "\"bad\"")]
        [TestCase("blsPubkeyCompressed", "null")]
        [TestCase("blsPubkeyCompressed", "\"0\"")]
        [TestCase("blsPubkeyCompressed", "\"111\"")]
        public async Task MalformedValidatorField_ThrowsJsonException(string property, string value)
        {
            // Arrange
            using var document = JsonDocument.Parse(Validator);
            var validator = "{" + string.Join(",", document.RootElement.EnumerateObject().Select(member =>
                $"\"{member.Name}\":" + (member.Name == property ? value : member.Value.GetRawText()))) + "}";
            var (client, _) = Make($$$"""{"context":{"slot":42},"value":{"epoch":7,"totalStake":1,"validators":[{{{validator}}}]}}""");

            // Act
            var act = () => client.GetVatActiveSetRankMapAsync(8);

            // Assert
            await act.Should().ThrowAsync<JsonException>();
        }

        [TestCase("rank")]
        [TestCase("votePubkey")]
        [TestCase("nodePubkey")]
        [TestCase("blsPubkeyCompressed")]
        [TestCase("stake")]
        public async Task MissingValidatorField_ThrowsJsonException(string property)
        {
            // Arrange
            using var document = JsonDocument.Parse(Validator);
            var validator = "{" + string.Join(",", document.RootElement.EnumerateObject()
                .Where(member => member.Name != property).Select(member => $"\"{member.Name}\":{member.Value.GetRawText()}")) + "}";
            var (client, _) = Make($$$"""{"context":{"slot":42},"value":{"epoch":7,"totalStake":1,"validators":[{{{validator}}}]}}""");

            // Act
            var act = () => client.GetVatActiveSetRankMapAsync(8);

            // Assert
            await act.Should().ThrowAsync<JsonException>();
        }

        [TestCase(-32601, "Method not found")]
        [TestCase(-32016, "Minimum context slot has not been reached")]
        public async Task NodeError_IsPreserved(int code, string message)
        {
            // Arrange
            var handler = new FakeHttpMessageHandler($$$"""{"jsonrpc":"2.0","error":{"code":{{{code}}},"message":"{{{message}}}"},"id":1}""");
            var client = new SolanaRpcClient(new(handler) { BaseAddress = new("http://localhost") });

            // Act
            var act = () => client.GetVatActiveSetRankMapAsync(8);

            // Assert
            var error = (await act.Should().ThrowAsync<RpcException>()).Which;
            error.Code.Should().Be(code);
            error.Message.Should().Be($"RPC error {code}: {message}");
        }
    }

    [TestFixture]
    public sealed class GetLeaderScheduleWithOptionsAsync
    {
        [TestCase(true)]
        [TestCase(false)]
        public async Task ExplicitKeySelection_PreservesIdentityFilter(bool keyByVoteAccount)
        {
            // Arrange
            var (client, handler) = Make($$$"""{"{{{VoteAccount}}}":[0,3]}""");

            // Act
            var result = await client.GetLeaderScheduleWithOptionsAsync(new()
            {
                Identity = PublicKey.Parse(Identity),
                KeyByVoteAccount = keyByVoteAccount,
                Commitment = Commitment.Finalized
            });

            // Assert
            result![VoteAccount].Should().Equal(0ul, 3ul);
            using var request = JsonDocument.Parse(handler.CapturedRequestBody!);
            var parameters = request.RootElement.GetProperty("params");
            parameters[0].ValueKind.Should().Be(JsonValueKind.Null);
            parameters[1].GetProperty("identity").GetString().Should().Be(Identity);
            parameters[1].GetProperty("keyByVoteAccount").GetBoolean().Should().Be(keyByVoteAccount);
            parameters[1].GetProperty("commitment").GetString().Should().Be("finalized");
        }

        [Test]
        public async Task DefaultOptions_OmitKeySelection()
        {
            // Arrange
            var (client, handler) = Make("null");

            // Act
            await client.GetLeaderScheduleWithOptionsAsync(new());

            // Assert
            handler.CapturedRequestBody.Should().Be(
                """{"jsonrpc":"2.0","id":1,"method":"getLeaderSchedule","params":[null,{}]}""");
        }
    }

    [TestFixture]
    public sealed class SimulateTransactionAsync
    {
        [Test]
        public async Task CompiledEncoding_PreservesNumericIndicesAndData()
        {
            // Arrange
            var (client, handler) = Simulation(""" "innerInstructions":[{"index":255,"instructions":[{"programIdIndex":254,"accounts":[0,255],"data":"3Bxs4MRuzBrJuBkB","stackHeight":4294967295}]}]""");

            // Act
            var result = await client.SimulateTransactionAsync([1, 2, 3], new()
            {
                InnerInstructions = true,
                InnerInstructionsEncoding = RpcTransactionEncoding.Json
            });

            // Assert
            handler.CapturedRequestBody.Should().Be(
                """{"jsonrpc":"2.0","id":1,"method":"simulateTransaction","params":["AQID",{"encoding":"base64","sigVerify":false,"replaceRecentBlockhash":false,"commitment":"confirmed","innerInstructions":true,"innerInstructionsEncoding":"json"}]}""");
            result.InnerInstructions.Should().BeNull();
            var group = result.CompiledInnerInstructions.Should().ContainSingle().Subject;
            group.Index.Should().Be(255);
            var instruction = group.Instructions.Should().ContainSingle().Subject;
            instruction.ProgramIdIndex.Should().Be(254);
            instruction.Accounts.Should().Equal(0, 255);
            instruction.Data.Should().Be("3Bxs4MRuzBrJuBkB");
            instruction.StackHeight.Should().Be(uint.MaxValue);
        }

        [TestCase(null)]
        [TestCase(RpcTransactionEncoding.JsonParsed)]
        public async Task ParsedEncoding_PreservesRecognizedAndUnknownPrograms(RpcTransactionEncoding? encoding)
        {
            // Arrange
            var (client, handler) = Simulation($$$""" "innerInstructions":[{"index":0,"instructions":[{"program":"system","programId":"{{{Identity}}}","parsed":{"type":"transfer","info":{"lamports":1}},"stackHeight":2},{"programId":"{{{VoteAccount}}}","accounts":["{{{Identity}}}"],"data":"12","stackHeight":null}]}]""");

            // Act
            var result = await client.SimulateTransactionAsync([1], new() { InnerInstructions = true, InnerInstructionsEncoding = encoding });

            // Assert
            result.CompiledInnerInstructions.Should().BeNull();
            var instructions = result.InnerInstructions.Should().ContainSingle().Subject.Instructions;
            instructions[0].Parsed!.Type.Should().Be("transfer");
            instructions[1].ProgramId.Should().Be(PublicKey.Parse(VoteAccount));
            instructions[1].Accounts.Should().Equal(PublicKey.Parse(Identity));
            instructions[1].Data.Should().Be("12");
            using var request = JsonDocument.Parse(handler.CapturedRequestBody!);
            var config = request.RootElement.GetProperty("params")[1];
            config.TryGetProperty("innerInstructionsEncoding", out var wireEncoding).Should().Be(encoding is not null);
            if (encoding is not null)
                wireEncoding.GetString().Should().Be("jsonParsed");
        }

        [TestCase(RpcTransactionEncoding.Json, "[]")]
        [TestCase(RpcTransactionEncoding.Json, """[{"index":255,"instructions":[]}]""")]
        [TestCase(RpcTransactionEncoding.JsonParsed, "[]")]
        [TestCase(RpcTransactionEncoding.JsonParsed, """[{"index":255,"instructions":[]}]""")]
        public async Task EmptyInstructions_PreserveGroupsAndRequestedEncoding(RpcTransactionEncoding encoding, string groups)
        {
            // Arrange
            var (client, _) = Simulation($$$""" "innerInstructions":{{{groups}}}""");

            // Act
            var result = await client.SimulateTransactionAsync([1], new() { InnerInstructions = true, InnerInstructionsEncoding = encoding });

            // Assert
            if (encoding is RpcTransactionEncoding.Json)
            {
                result.InnerInstructions.Should().BeNull();
                result.CompiledInnerInstructions.Should().HaveCount(groups == "[]" ? 0 : 1);
                if (groups != "[]")
                    result.CompiledInnerInstructions![0].Index.Should().Be(255);
            }
            else
            {
                result.CompiledInnerInstructions.Should().BeNull();
                result.InnerInstructions.Should().HaveCount(groups == "[]" ? 0 : 1);
                if (groups != "[]")
                    result.InnerInstructions![0].Index.Should().Be(255);
            }
        }

        [TestCase(RpcTransactionEncoding.Binary)]
        [TestCase(RpcTransactionEncoding.Base58)]
        [TestCase(RpcTransactionEncoding.Base64)]
        [TestCase((RpcTransactionEncoding)999)]
        public async Task UnsupportedEncoding_ThrowsBeforeTransport(RpcTransactionEncoding encoding)
        {
            // Arrange
            var (client, handler) = Simulation(""" "innerInstructions":null""");

            // Act
            var act = () => client.SimulateTransactionAsync([1], new() { InnerInstructionsEncoding = encoding });

            // Assert
            await act.Should().ThrowAsync<ArgumentOutOfRangeException>().WithParameterName("options");
            handler.CapturedRequestBody.Should().BeNull();
        }

        [TestCase("""[{"index":0,"instructions":[{"programIdIndex":256,"accounts":[],"data":"","stackHeight":null}]}]""")]
        [TestCase("""[{"index":0,"instructions":[{"programIdIndex":0,"accounts":[-1],"data":"","stackHeight":null}]}]""")]
        [TestCase("""[{"index":0,"instructions":[{"programIdIndex":0,"accounts":null,"data":"","stackHeight":null}]}]""")]
        [TestCase("""[{"index":0,"instructions":[{"programIdIndex":0,"accounts":[],"data":null,"stackHeight":null}]}]""")]
        [TestCase("""[{"index":0,"instructions":[{"programIdIndex":0,"accounts":[],"data":""}]}]""")]
        [TestCase("""[{"index":0,"instructions":[{"programIdIndex":0,"accounts":[],"data":"","stackHeight":4294967296}]}]""")]
        [TestCase("""[{"index":0,"instructions":[{"programIdIndex":0,"programId":"11111111111111111111111111111111","accounts":[],"data":"","stackHeight":null}]}]""")]
        [TestCase("""[{"index":0,"instructions":[{"programIdIndex":0,"accounts":[],"data":"","stackHeight":null},{"programId":"11111111111111111111111111111111","accounts":[],"data":"","stackHeight":null}]}]""")]
        [TestCase("""[{"index":256,"instructions":[]}]""")]
        [TestCase("""[{"instructions":[]}]""")]
        [TestCase("""[{"index":0,"instructions":[null]}]""")]
        [TestCase("""[{"index":0,"instructions":null}]""")]
        [TestCase("[null]")]
        [TestCase("{}")]
        public async Task MalformedInstructions_ThrowJsonException(string groups)
        {
            // Arrange
            var (client, _) = Simulation($$$""" "innerInstructions":{{{groups}}}""");

            // Act
            var act = () => client.SimulateTransactionAsync([1], new() { InnerInstructions = true, InnerInstructionsEncoding = RpcTransactionEncoding.Json });

            // Assert
            await act.Should().ThrowAsync<JsonException>();
        }

        [Test]
        public void ParsedPropertyInitializer_PreservesWirePropertyAndSourceCompatibility()
        {
            // Arrange
            var result = new SimulateTransactionResult
            {
                Err = null,
                InnerInstructions = [new() { Index = 4, Instructions = [] }]
            };

            // Act
            var json = JsonSerializer.Serialize(result, RpcJson.Options.GetTypeInfo<SimulateTransactionResult>());
            using var document = JsonDocument.Parse(json);

            // Assert
            var groups = document.RootElement.GetProperty("innerInstructions");
            groups.GetArrayLength().Should().Be(1);
            groups[0].GetProperty("index").GetByte().Should().Be(4);
            groups[0].GetProperty("instructions").GetArrayLength().Should().Be(0);
        }

        [TestCase("null")]
        [TestCase("[]")]
        public async Task DefaultParsedResponse_RemainsSourceCompatible(string groups)
        {
            // Arrange
            var (client, _) = Simulation($$$""" "innerInstructions":{{{groups}}}""");

            // Act
            var result = await client.SimulateTransactionAsync([1]);

            // Assert
            var parsed = result.InnerInstructions;
            result.CompiledInnerInstructions.Should().BeNull();
            if (groups == "null")
                parsed.Should().BeNull();
            else
                parsed.Should().BeEmpty();
        }
    }

    [TestFixture]
    public sealed class GetInflationRewardAsync
    {
        [TestCase(null, null)]
        [TestCase("null", null)]
        [TestCase("0", 0ul)]
        [TestCase("7", 7ul)]
        [TestCase("18446744073709551615", ulong.MaxValue)]
        public async Task BlockComponent_PreservesMissingNullZeroAndPositiveValues(string? wireValue, ulong? expected)
        {
            // Arrange
            var blockReward = wireValue is null ? string.Empty : $",\"blockRewardAmount\":{wireValue}";
            var (client, _) = Make($$$"""[{"epoch":1,"effectiveSlot":2,"amount":17,"postBalance":18{{{blockReward}}}}]""");

            // Act
            var result = await client.GetInflationRewardAsync([PublicKey.Parse(Identity)]);

            // Assert
            var reward = result.Should().ContainSingle().Subject!;
            reward.Amount.Should().Be(17);
            reward.BlockRewardAmount.Should().Be(expected);
        }

        [TestCase("-1")]
        [TestCase("18446744073709551616")]
        [TestCase("\"7\"")]
        public async Task MalformedBlockComponent_ThrowsJsonException(string value)
        {
            // Arrange
            var (client, _) = Make($$$"""[{"epoch":1,"effectiveSlot":2,"amount":17,"postBalance":18,"blockRewardAmount":{{{value}}}}]""");

            // Act
            var act = () => client.GetInflationRewardAsync([PublicKey.Parse(Identity)]);

            // Assert
            await act.Should().ThrowAsync<JsonException>();
        }
    }

    [TestFixture]
    public sealed class TransactionMetadata
    {
        [TestCase(null, null)]
        [TestCase("null", null)]
        [TestCase("0", 0u)]
        [TestCase("4294967295", uint.MaxValue)]
        public void LoadedDataSize_PreservesOmittedNullAndUint32Values(string? value, uint? expected)
        {
            // Arrange
            var member = value is null ? string.Empty : $",\"loadedAccountsDataSize\":{value}";
            var json = "{" + Metadata + member + "}";

            // Act
            var binary = JsonSerializer.Deserialize(json, RpcJson.Options.GetTypeInfo<TransactionMeta>());
            var parsed = JsonSerializer.Deserialize(json, RpcJson.Options.GetTypeInfo<ParsedTransactionMeta>());

            // Assert
            binary!.LoadedAccountsDataSize.Should().Be(expected);
            parsed!.LoadedAccountsDataSize.Should().Be(expected);
        }

        [TestCase("-1")]
        [TestCase("4294967296")]
        [TestCase("1.5")]
        [TestCase("\"1\"")]
        public void MalformedLoadedDataSize_ThrowsJsonException(string value)
        {
            // Arrange
            var json = "{" + Metadata + ",\"loadedAccountsDataSize\":" + value + "}";

            // Act
            var binary = () => JsonSerializer.Deserialize(json, RpcJson.Options.GetTypeInfo<TransactionMeta>());
            var parsed = () => JsonSerializer.Deserialize(json, RpcJson.Options.GetTypeInfo<ParsedTransactionMeta>());

            // Assert
            binary.Should().Throw<JsonException>();
            parsed.Should().Throw<JsonException>();
        }

        [TestCase("VATDebit", -7)]
        [TestCase("BlockRevenueSharing", 7)]
        [TestCase("Staking", 10)]
        public void StableRewards_PreserveTypeAndSignedAmounts(string type, long lamports)
        {
            // Arrange
            var json = "{" + Metadata + $$$""", "rewards":[{"pubkey":"{{{Identity}}}","lamports":{{{lamports}}},"postBalance":10,"rewardType":"{{{type}}}"}]}""";

            // Act
            var binary = JsonSerializer.Deserialize(json, RpcJson.Options.GetTypeInfo<TransactionMeta>());
            var parsed = JsonSerializer.Deserialize(json, RpcJson.Options.GetTypeInfo<ParsedTransactionMeta>());

            // Assert
            binary!.Rewards.Should().ContainSingle().Which.RewardType.Should().Be(type);
            binary.Rewards![0].Lamports.Should().Be(lamports);
            parsed!.Rewards.Should().ContainSingle().Which.RewardType.Should().Be(type);
            parsed.Rewards![0].Lamports.Should().Be(lamports);
        }
    }
}
