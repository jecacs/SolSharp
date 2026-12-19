// The Native AOT smoke check: published with PublishAot and run as a native binary in CI, it exercises
// the paths that would break if reflection crept back in - the source-generated JSON pipeline (request
// serialization, response envelopes, the hand-written converters), Ed25519 signing, transaction
// compilation and serialization, and PDA/ATA derivation. Everything runs offline against a canned
// HTTP handler; any failure throws and fails the job through the non-zero exit code.
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SolSharp.Core.Primitives;
using SolSharp.Programs;
using SolSharp.Rpc;
using SolSharp.Wallet;

const string blockhash = "CktRuQ2mttgRGkXJtyksdKHjUdc2C4TgDzyB98oEzy8";
const string systemProgram = "11111111111111111111111111111111";
const string signatureBase58 = "5VERv8NMvzbJMEkV8xnrLkEaWRtSz9CosKDYjCJjBRnbJLgp8uirBgmQpjKhoR4tjF3ZpRzrFmBV6UjKdiSZkQUW";

using var keypair = Keypair.FromSeed(new byte[32]);
var message = "solsharp aot smoke"u8.ToArray();
var signature = keypair.SignSignature(message);
Check(signature.Verify(keypair.PublicKey, message), "typed sign/verify round-trip");

var keyJson = keypair.ToJsonArray();
using var importedKeypair = Keypair.FromJsonArray(keyJson);
Check(importedKeypair.PublicKey == keypair.PublicKey, "AOT key-file export/import");

CheckMnemonicImports();

var offchain = OffchainMessage.Create("solsharp aot off-chain smoke");
var offchainSignature = offchain.Sign(keypair);
var parsedOffchain = OffchainMessage.Deserialize(offchain.Serialize());
Check(parsedOffchain.Verify(keypair.PublicKey, offchainSignature), "off-chain message round-trip");

var exportedSecret = keypair.ToBytes();
try
{
    using var importedSecret = Keypair.FromSecretKey(exportedSecret);
    Check(importedSecret.PublicKey == keypair.PublicKey, "64-byte secret export/import");
}
finally
{
    CryptographicOperations.ZeroMemory(exportedSecret);
}

var recipient = PublicKey.Parse(systemProgram);
using var blsKeypair = BlsKeypair.Derive(Enumerable.Range(0, 32).Select(static value => (byte)value).ToArray());
var blsSignature = blsKeypair.Sign(message);
var blsProof = blsKeypair.CreateVoteProofOfPossession(recipient);
Check(blsKeypair.Verify(blsSignature, message), "BLS sign/verify through PoP-verified keypair boundary");
Check(
    blsKeypair.PublicKey.VerifyVoteProofOfPossession(blsProof, recipient),
    "BLS vote proof-of-possession binding");
Check(BlsPublicKey.Parse(blsKeypair.PublicKey.ToString()).Equals(blsKeypair.PublicKey), "BLS base64 round-trip");
using var secondBlsKeypair = BlsKeypair.Derive(Enumerable.Range(1, 32).Select(static value => (byte)value).ToArray());
var firstVerifiedBlsKey = blsKeypair.PublicKey.VerifyAndWrapProofOfPossession(
    blsKeypair.CreateProofOfPossession("aot-aggregate"u8),
    "aot-aggregate"u8);
var secondVerifiedBlsKey = secondBlsKeypair.PublicKey.VerifyAndWrapProofOfPossession(
    secondBlsKeypair.CreateProofOfPossession("aot-aggregate"u8),
    "aot-aggregate"u8);
var aggregateBlsKey = BlsAggregatePublicKey.Aggregate([firstVerifiedBlsKey, secondVerifiedBlsKey]);
var aggregateBlsSignature = BlsSignature.Aggregate([blsSignature, secondBlsKeypair.Sign(message)]);
Check(aggregateBlsKey.Verify(aggregateBlsSignature, message), "BLS same-message aggregate verification");
var blsKeypairBytes = blsKeypair.ToBytes();
byte[]? blsKeypairJson = null;
try
{
    blsKeypairJson = blsKeypair.ToJsonUtf8Bytes();
    using var importedBls = BlsKeypair.FromBytes(blsKeypairBytes);
    using var jsonBls = BlsKeypair.FromJsonArray(blsKeypairJson);
    Check(importedBls.PublicKey.Equals(jsonBls.PublicKey), "BLS keypair binary/JSON round-trip");
}
finally
{
    CryptographicOperations.ZeroMemory(blsKeypairBytes);
    if (blsKeypairJson is not null)
        CryptographicOperations.ZeroMemory(blsKeypairJson);
}

var transferInstruction = SystemProgram.Transfer(keypair.PublicKey, recipient, 1_000_000);
var transactionMessage = new TransactionBuilder()
    .SetFeePayer(keypair.PublicKey)
    .SetRecentBlockhash(blockhash)
    .AddInstruction(transferInstruction)
    .BuildMessage();

var transaction = Transaction.Create(transactionMessage).Sign(keypair);
var wire = transaction.Serialize();
Check(wire.Length == transaction.GetSerializedLength(), "transaction serialization length");
Check(transaction.VerifyAndHashMessage() == transaction.GetMessageHash(), "transaction verify and message hash");

var v1Message = new TransactionBuilder()
    .SetFeePayer(keypair.PublicKey)
    .SetRecentBlockhash(blockhash)
    .SetV1Config(new()
    {
        ComputeUnitLimit = 200_000,
        LoadedAccountsDataSizeLimit = 64 * 1024
    })
    .AddInstruction(SystemProgram.Transfer(keypair.PublicKey, recipient, 1))
    .BuildMessageV1();
var v1Transaction = Transaction.Create(v1Message).SignAll(keypair);
var v1Wire = v1Transaction.Serialize();
var parsedV1 = Transaction.Deserialize(v1Wire);
Check(parsedV1.Version == TransactionVersion.V1 && parsedV1.VerifySignatures(), "V1 transaction round-trip");

var expandedV1 = new TransactionBuilder()
    .SetFeePayer(keypair.PublicKey)
    .SetRecentBlockhash(blockhash)
    .SetV1AdmissionOptions(new() { AccountLockLimit96Active = true })
    .AddInstruction(new()
    {
        ProgramId = recipient,
        Accounts =
        [
            .. Enumerable.Range(1, 63).Select(static value =>
                AccountMeta.Readonly(new([.. Enumerable.Repeat((byte)value, PublicKey.Length)])))
        ],
        Data = []
    })
    .BuildMessageV1();
var expandedTransaction = Transaction.Deserialize(Transaction.Create(expandedV1).SignAll(keypair).Serialize());
expandedTransaction.ValidateV1ForSubmission(new() { AccountLockLimit96Active = true });
Check(expandedTransaction.Message.AccountKeys.Count == 65 && expandedTransaction.VerifySignatures(), "V1 96-account admission opt-in");
var defaultAdmissionRejected = false;
try
{
    expandedTransaction.ValidateV1ForSubmission(new());
}
catch (FormatException)
{
    defaultAdmissionRejected = true;
}

Check(defaultAdmissionRejected, "V1 default 64-account admission rejection");

var (pda, _) = ProgramDerivedAddress.FindProgramAddress(["smoke"u8.ToArray()], recipient);
var ata = AssociatedTokenAccount.GetAddress(keypair.PublicKey, recipient);
Check(pda != default && ata != default, "PDA/ATA derivation");

var instructionSysvar = InstructionsSysvar.Serialize([transferInstruction]);
var introspected = InstructionsSysvar.ReadInstruction(instructionSysvar, 0);
Check(introspected.ProgramId == SystemProgram.ProgramId, "Instructions sysvar round-trip");

var handler = new CannedRpcHandler();
using var http = new HttpClient(handler);
http.BaseAddress = new("http://localhost");
var client = new SolanaRpcClient(http);

var latest = await client.GetLatestBlockhashAsync();
Check(latest.Blockhash == blockhash, "getLatestBlockhash");

var account = await client.GetAccountInfoAsync(recipient);
Check(account is { Lamports: 42, Data: [1, 2, 3] }, "getAccountInfo");

var programAccounts = await client.GetProgramAccountsAsync(
    recipient,
    new()
    {
        Filters =
        [
            AccountFilter.MemoryCompareRaw(ulong.MaxValue, [0, 1, 2]),
            AccountFilter.TokenAccountState()
        ]
    });
Check(programAccounts.Count == 0, "getProgramAccounts full filter union");

var simulation = await client.SimulateTransactionAsync(
    wire,
    new() { Accounts = [recipient], InnerInstructions = true });
Check(
    simulation is
    {
        Fee: 5_000,
        LoadedAccountsDataSize: 3,
        Accounts: [{ Space: 3 }],
        ReturnData.Data: [4, 5],
        InnerInstructions: [{ Index: 0, Instructions: [{ Program: "system", Parsed.Type: "transfer" }, { Data: "12" }] }],
        CompiledInnerInstructions: null
    },
    "simulateTransaction current fields and parsed CPI");

var compiledSimulation = await client.SimulateTransactionAsync(
    wire,
    new() { InnerInstructions = true, InnerInstructionsEncoding = RpcTransactionEncoding.Json });
Check(
    compiledSimulation is
    {
        InnerInstructions: null,
        CompiledInnerInstructions: [{ Index: 0, Instructions: [{ ProgramIdIndex: 1, Accounts: [0, 1], Data: "12", StackHeight: 2 }] }]
    },
    "simulateTransaction compiled CPI");

var rankMap = await client.GetVatActiveSetRankMapAsync(8, new() { Identity = recipient, MinContextSlot = 3 });
Check(
    rankMap is { Context.Slot: 42, Value: { Epoch: 7, TotalStake: 100, Validators: [{ Rank: 0, Stake: 100 }] } } &&
    rankMap.Value.Validators[0].NodePublicKey == recipient &&
    rankMap.Value.Validators[0].VotePublicKey.ToString() == "Vote111111111111111111111111111111111111111" &&
    rankMap.Value.Validators[0].BlsPublicKeyCompressed == new string('1', 48),
    "getVatActiveSetRankMap typed context and validator");
using (var request = JsonDocument.Parse(handler.LastRequestBody!))
{
    var parameters = request.RootElement.GetProperty("params");
    Check(
        parameters[0].GetUInt64() == 8 &&
        parameters[1].GetProperty("identity").GetString() == systemProgram &&
        parameters[1].GetProperty("minContextSlot").GetUInt64() == 3,
        "getVatActiveSetRankMap request options");
}

var rewards = await client.GetInflationRewardAsync([recipient]);
Check(rewards is [{ Amount: 17, BlockRewardAmount: 7 }], "getInflationReward block reward component");

var agGenesis = await client.GetAgGenesisCertificateAsync();
Check(agGenesis is null, "getAgGenesisCert nullable result");

var rawV1 = await client.GetTransactionAsync(signatureBase58);
Check(
    rawV1 is { Transaction: [0x81, 1, 2, 3] } && rawV1.Version?.Number == 1,
    "default raw transaction V1 read");
using (var request = JsonDocument.Parse(handler.LastRequestBody!))
{
    Check(
        request.RootElement.GetProperty("params")[1].GetProperty("maxSupportedTransactionVersion").GetInt32() == 1,
        "default raw transaction V1 request");
}

var parsedRpcV1 = await client.GetParsedTransactionAsync(signatureBase58);
Check(
    parsedRpcV1?.Message.TransactionConfig is
    {
        PriorityFee: 5_000,
        ComputeUnitLimit: 200_000,
        LoadedAccountsDataSizeLimit: 65_536,
        HeapSize: 32_768
    },
    "parsed transaction V1 config");
using (var request = JsonDocument.Parse(handler.LastRequestBody!))
{
    Check(
        request.RootElement.GetProperty("params")[1].GetProperty("maxSupportedTransactionVersion").GetInt32() == 1,
        "default parsed transaction V1 request");
}

var freshTransaction = await client.GetTransactionWithOptionsAsync(
    signatureBase58,
    new()
    {
        Encoding = RpcTransactionEncoding.Base64,
        Commitment = Commitment.Finalized,
        MinContextSlot = 3
    });
Check(freshTransaction?.GetProperty("version").GetInt32() == 1, "configured transaction V1 read");
using (var request = JsonDocument.Parse(handler.LastRequestBody!))
{
    var config = request.RootElement.GetProperty("params")[1];
    Check(
        config.GetProperty("minContextSlot").GetUInt64() == 3 &&
        config.GetProperty("commitment").GetString() == "finalized" &&
        config.GetProperty("maxSupportedTransactionVersion").GetInt32() == 1,
        "transaction freshness request");
}

var statuses = await client.GetSignatureStatusesWithOptionsAsync(
    [signatureBase58],
    new()
    {
        SearchTransactionHistory = true,
        Commitment = Commitment.Finalized,
        MinContextSlot = 3
    });
Check(statuses is [{ Slot: 3, ConfirmationStatus: "finalized", IsError: false }], "signature status response");
using (var request = JsonDocument.Parse(handler.LastRequestBody!))
{
    var config = request.RootElement.GetProperty("params")[1];
    Check(
        config.GetProperty("searchTransactionHistory").GetBoolean() &&
        config.GetProperty("commitment").GetString() == "finalized" &&
        config.GetProperty("minContextSlot").GetUInt64() == 3,
        "signature status freshness request");
}

var sent = await client.SendTransactionAsync(wire);
Check(sent == signatureBase58, "sendTransaction");

Console.WriteLine("AOT smoke passed.");

static void Check(bool condition, string what)
{
    if (condition)
    {
        Console.WriteLine($"ok: {what}");
        return;
    }

    throw new InvalidOperationException($"AOT smoke failed: {what}.");
}

static void CheckMnemonicImports()
{
    const string mnemonic = "abandon abandon abandon abandon abandon abandon abandon abandon abandon abandon abandon about";
    const string path = "m/44'/501'/0'/0'";
    var asciiSeed = Bip39.ToSeed(mnemonic, "TREZOR");
    try
    {
        Check(
            asciiSeed.AsSpan().SequenceEqual(Convert.FromHexString(
                "c55257c360c07c72029aebc1b53c05ed0362ada38ead3e3e9efa3708e5349553" +
                "1f09a6987599d18264c1e1c92f2cf141630c7a3c4ab7c81b2f001698e7463b04")),
            "BIP-39 ASCII reference vector");
    }
    finally
    {
        CryptographicOperations.ZeroMemory(asciiSeed);
    }

    using var asciiDirect = Keypair.FromMnemonic(mnemonic);
    using var asciiPath = Keypair.FromMnemonicAtPath(mnemonic, path);
    Check(asciiDirect.PublicKey.ToString() == "EHqmfkN89RJ7Y33CXM6uCzhVeuywHoJXZZLszBHHZy7o", "ASCII mnemonic direct import");
    Check(asciiPath.PublicKey.ToString() == "HAgk14JpMQLgt6rVgv7cBQFJWFto5Dqxi472uT3DKpqk", "ASCII mnemonic path import");

    using var rawDirect = Keypair.FromMnemonicWithoutNormalization(mnemonic, "café");
    using var rawPath = Keypair.FromMnemonicAtPathWithoutNormalization(mnemonic, path, "café");
    var rawDirectSeed = rawDirect.ToSeedBytes();
    var rawPathSeed = rawPath.ToSeedBytes();
    try
    {
        Check(
            rawDirectSeed.AsSpan().SequenceEqual(Convert.FromHexString("3f71749629d237c8505c83d334e9a05d9430650ee41a5da768cb4bfe1ebd0882")),
            "raw UTF-8 direct recovery vector");
        Check(
            rawPathSeed.AsSpan().SequenceEqual(Convert.FromHexString("c9feafc00cc23e7f9925b4b410f70ffb8e31e369e8cd912a2788827030a137a1")),
            "raw UTF-8 path recovery vector");
    }
    finally
    {
        CryptographicOperations.ZeroMemory(rawDirectSeed);
        CryptographicOperations.ZeroMemory(rawPathSeed);
    }

    if ("é".Normalize(NormalizationForm.FormKD) == "e\u0301")
    {
        using var normalized = Keypair.FromMnemonic(mnemonic, "café");
        using var decomposed = Keypair.FromMnemonic(mnemonic, "cafe\u0301");
        using var normalizedPath = Keypair.FromMnemonicAtPath(mnemonic, path, "café");
        using var decomposedPath = Keypair.FromMnemonicAtPath(mnemonic, path, "cafe\u0301");
        Check(normalized.PublicKey == decomposed.PublicKey, "BIP-39 Unicode direct normalization");
        Check(normalizedPath.PublicKey == decomposedPath.PublicKey, "BIP-39 Unicode path normalization");
    }
    else
    {
        foreach (var (phrase, passphrase) in new[] { (mnemonic, "café"), (mnemonic, "cafe\u0301"), ("académie", "") })
        {
            CheckThrows<PlatformNotSupportedException>(
                () => CryptographicOperations.ZeroMemory(Bip39.ToSeed(phrase, passphrase)),
                "invariant BIP-39 non-ASCII seed rejection");
            CheckThrows<PlatformNotSupportedException>(
                () =>
                {
                    using var rejected = Keypair.FromMnemonic(phrase, passphrase);
                },
                "invariant BIP-39 non-ASCII direct rejection");
            CheckThrows<PlatformNotSupportedException>(
                () =>
                {
                    using var rejected = Keypair.FromMnemonicAtPath(phrase, path, passphrase);
                },
                "invariant BIP-39 non-ASCII path rejection");
        }
    }

    CheckThrows<ArgumentException>(
        static () => CryptographicOperations.ZeroMemory(Bip39.ToSeed(mnemonic, "\ud800")),
        "malformed UTF-16 normalized rejection");
    CheckThrows<ArgumentException>(
        static () => CryptographicOperations.ZeroMemory(Bip39.ToSeedWithoutNormalization(mnemonic, "\ud800")),
        "malformed UTF-16 raw rejection");
    CheckThrows<FormatException>(
        static () => CryptographicOperations.ZeroMemory(Slip10.DeriveEd25519(new byte[16], "m/1\0'")),
        "SLIP-0010 NUL index rejection");
}

static void CheckThrows<TException>(Action action, string what)
    where TException : Exception
{
    try
    {
        action();
    }
    catch (TException)
    {
        Check(true, what);
        return;
    }

    Check(false, what);
}

/// <summary>Answers each JSON-RPC method with a canned response, keyed on the request body.</summary>
internal sealed class CannedRpcHandler : HttpMessageHandler
{
    private const string LatestBlockhashJson =
        """{"jsonrpc":"2.0","result":{"context":{"slot":1},"value":{"blockhash":"CktRuQ2mttgRGkXJtyksdKHjUdc2C4TgDzyB98oEzy8","lastValidBlockHeight":100}},"id":1}""";

    private const string AccountInfoJson =
        """{"jsonrpc":"2.0","result":{"context":{"slot":1},"value":{"data":["AQID","base64"],"executable":false,"lamports":42,"owner":"11111111111111111111111111111111","rentEpoch":0}},"id":1}""";

    private const string ProgramAccountsJson =
        """{"jsonrpc":"2.0","result":[],"id":1}""";

    private const string SimulateTransactionJson =
        """{"jsonrpc":"2.0","result":{"context":{"slot":2,"apiVersion":"3.1.0"},"value":{"err":null,"logs":[],"accounts":[{"lamports":42,"data":["AQID","base64"],"owner":"11111111111111111111111111111111","executable":false,"rentEpoch":0,"space":3}],"unitsConsumed":10,"loadedAccountsDataSize":3,"returnData":{"programId":"11111111111111111111111111111111","data":["BAU=","base64"]},"innerInstructions":[{"index":0,"instructions":[{"program":"system","programId":"11111111111111111111111111111111","parsed":{"type":"transfer","info":{"lamports":1}},"stackHeight":2},{"programId":"11111111111111111111111111111111","accounts":["11111111111111111111111111111111"],"data":"12","stackHeight":null}]}],"fee":5000}},"id":1}""";

    private const string CompiledSimulateTransactionJson =
        """{"jsonrpc":"2.0","result":{"context":{"slot":2},"value":{"err":null,"innerInstructions":[{"index":0,"instructions":[{"programIdIndex":1,"accounts":[0,1],"data":"12","stackHeight":2}]}]}},"id":1}""";

    private const string VatActiveSetRankMapJson =
        """{"jsonrpc":"2.0","result":{"context":{"slot":42},"value":{"epoch":7,"totalStake":100,"validators":[{"rank":0,"votePubkey":"Vote111111111111111111111111111111111111111","nodePubkey":"11111111111111111111111111111111","blsPubkeyCompressed":"111111111111111111111111111111111111111111111111","stake":100}]}},"id":1}""";

    private const string InflationRewardJson =
        """{"jsonrpc":"2.0","result":[{"epoch":7,"effectiveSlot":8,"amount":17,"blockRewardAmount":7,"postBalance":117}],"id":1}""";

    private const string AgGenesisCertificateJson =
        """{"jsonrpc":"2.0","result":null,"id":1}""";

    private const string VersionedTransactionJson =
        """{"jsonrpc":"2.0","result":{"slot":3,"blockTime":null,"transaction":["gQECAw==","base64"],"meta":null,"version":1},"id":1}""";

    private const string ParsedVersionedTransactionJson =
        """{"jsonrpc":"2.0","result":{"slot":3,"blockTime":null,"transaction":{"signatures":["5VERv8NMvzbJMEkV8xnrLkEaWRtSz9CosKDYjCJjBRnbJLgp8uirBgmQpjKhoR4tjF3ZpRzrFmBV6UjKdiSZkQUW"],"message":{"accountKeys":[],"instructions":[],"recentBlockhash":"CktRuQ2mttgRGkXJtyksdKHjUdc2C4TgDzyB98oEzy8","transactionConfig":{"priorityFee":5000,"computeUnitLimit":200000,"loadedAccountsDataSizeLimit":65536,"heapSize":32768}}},"meta":null,"version":1},"id":1}""";

    private const string SendTransactionJson =
        """{"jsonrpc":"2.0","result":"5VERv8NMvzbJMEkV8xnrLkEaWRtSz9CosKDYjCJjBRnbJLgp8uirBgmQpjKhoR4tjF3ZpRzrFmBV6UjKdiSZkQUW","id":1}""";

    private const string SignatureStatusesJson =
        """{"jsonrpc":"2.0","result":{"context":{"slot":3},"value":[{"slot":3,"confirmations":null,"err":null,"status":{"Ok":null},"confirmationStatus":"finalized"}]},"id":1}""";

    internal string? LastRequestBody { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        LastRequestBody = body;
        var json = body switch
        {
            _ when body.Contains("getLatestBlockhash") => LatestBlockhashJson,
            _ when body.Contains("getProgramAccounts") => ProgramAccountsJson,
            _ when body.Contains("getAccountInfo") => AccountInfoJson,
            _ when body.Contains("simulateTransaction") && body.Contains("\"innerInstructionsEncoding\":\"json\"") => CompiledSimulateTransactionJson,
            _ when body.Contains("simulateTransaction") => SimulateTransactionJson,
            _ when body.Contains("getVatActiveSetRankMap") => VatActiveSetRankMapJson,
            _ when body.Contains("getInflationReward") => InflationRewardJson,
            _ when body.Contains("getAgGenesisCert") => AgGenesisCertificateJson,
            _ when body.Contains("getTransaction") && body.Contains("jsonParsed") => ParsedVersionedTransactionJson,
            _ when body.Contains("getTransaction") => VersionedTransactionJson,
            _ when body.Contains("getSignatureStatuses") => SignatureStatusesJson,
            _ when body.Contains("sendTransaction") => SendTransactionJson,
            _ => throw new InvalidOperationException($"Unexpected RPC request: {body}")
        };

        return new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
    }
}
