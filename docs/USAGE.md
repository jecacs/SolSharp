# SolSharp — Usage Guide

A task-oriented tour of SolSharp with copy-pasteable C# examples. For the high-level overview and design
notes see the [README](../README.md); for conventions and architecture see [AGENTS.md](../AGENTS.md).

This guide describes **SolSharp 5.0.0**. Start with [Upgrading from 4.x](#upgrading-from-4x) when
moving an existing application from the 4.0.2 release baseline. Node and program support are separate
from SDK availability; see [Node compatibility](#node-compatibility) before using a newer contract.

Every snippet targets **.NET 10** and uses the single `SolSharp` NuGet package, which bundles four
functional assemblies plus a minimal packaging facade — the namespaces `SolSharp.Core.*`, `SolSharp.Rpc`,
`SolSharp.Wallet`, and `SolSharp.Programs`.
Unless a snippet shows a narrower import list, start with this common preamble:

```csharp
using SolSharp.Core.Constants;
using SolSharp.Core.Encoding;
using SolSharp.Core.Primitives;
using SolSharp.Core.SysvarStates;
using SolSharp.Programs;
using SolSharp.Rpc;
using SolSharp.Rpc.Models;
using SolSharp.Rpc.Protocol;
using SolSharp.Rpc.Streaming;
using SolSharp.Wallet;
```

Each recipe uses application-supplied addresses, amounts, keys, or previously fetched data. Replace
placeholder values such as `"…"` and keep secrets outside source control. The blocks are independent
examples; choose the relevant recipe rather than concatenating the entire guide into one program.

## Contents

- [Installation](#installation)
- [Creating a client](#creating-a-client)
- [Upgrading from 4.x](#upgrading-from-4x)
- [Upgrading from 3.x](#upgrading-from-3x)
- [Node compatibility](#node-compatibility)
- [Keys and wallets](#keys-and-wallets)
- [Signed off-chain messages](#signed-off-chain-messages)
- [SOL and lamports](#sol-and-lamports)
- [Reading accounts](#reading-accounts)
- [SPL token accounts and mints](#spl-token-accounts-and-mints)
- [Sending your first transaction](#sending-your-first-transaction)
- [Simulating before sending](#simulating-before-sending)
- [Priority fees (compute budget)](#priority-fees-compute-budget)
- [SPL token transfers](#spl-token-transfers)
- [Advanced Token-2022 interfaces](#advanced-token-2022-interfaces)
- [Attaching a memo](#attaching-a-memo)
- [Native programs and account state](#native-programs-and-account-state)
- [Versioned (v0) transactions and address lookup tables](#versioned-v0-transactions-and-address-lookup-tables)
- [SIMD-0385 V1 transactions](#simd-0385-v1-transactions)
- [Decoding a transaction](#decoding-a-transaction)
- [Reading parsed transactions](#reading-parsed-transactions)
- [Cluster and validator info](#cluster-and-validator-info)
- [WebSocket subscriptions](#websocket-subscriptions)
- [Confirming a transaction](#confirming-a-transaction)
- [Durable nonces](#durable-nonces)
- [Program-derived addresses (PDAs)](#program-derived-addresses-pdas)
- [Batching RPC calls](#batching-rpc-calls)
- [Allocation-free serialization](#allocation-free-serialization)
- [Rate limits, custom endpoints, and headers](#rate-limits-custom-endpoints-and-headers)
- [Error handling](#error-handling)
- [Publishing with Native AOT](#publishing-with-native-aot)

## Installation

SolSharp ships as one NuGet package that bundles four functional assemblies plus a minimal packaging facade:

```bash
dotnet add package SolSharp
```

That single reference brings in every namespace — `SolSharp.Core.*`, `SolSharp.Rpc`, `SolSharp.Wallet`, and
`SolSharp.Programs` — so there's no juggling which project to add. Requires .NET 10 or later.

## Creating a client

The HTTP client is a typed `HttpClient` registered through dependency injection, so it gets a resilience
pipeline (retry on transient errors and HTTP 429) for free.

```csharp
using Microsoft.Extensions.DependencyInjection;
using SolSharp.Rpc;

// In an app with a DI container (ASP.NET, Worker, Generic Host):
services.AddSolanaRpc("https://api.mainnet-beta.solana.com");
// ...then inject SolanaRpcClient wherever you need it.
```

In a console app or test, build a provider once and resolve the client:

```csharp
using Microsoft.Extensions.DependencyInjection;
using SolSharp.Rpc;

var provider = new ServiceCollection()
    .AddSolanaRpc("https://api.mainnet-beta.solana.com")
    .Services
    .BuildServiceProvider();

var rpc = provider.GetRequiredService<SolanaRpcClient>();
```

The WebSocket client can be constructed directly:

```csharp
using SolSharp.Rpc.Streaming;

await using var ws = new SolanaWsClient();
await ws.ConnectAsync(new Uri("wss://api.mainnet-beta.solana.com"));
```

Or let the container manage it: `AddSolanaWs` registers `SolanaWsClient` as a singleton wired to the
registered `ILoggerFactory` and disposes it on shutdown. You still open the connection yourself:

```csharp
services.AddSolanaWs(new SolanaWsClientOptions
{
    MaxReconnectAttempts = 10,
    ReceiveTimeout = TimeSpan.FromMinutes(2),   // opt-in: only for high-frequency subscriptions
    MaxMessageSizeBytes = 64 * 1024 * 1024,
    SubscriptionBufferCapacity = 1024,
    MaxBufferedNotificationBytesPerSubscription = 64L * 1024 * 1024,
    MaxBufferedNotificationBytesTotal = 256L * 1024 * 1024,
    MaxPendingSubscriptionRequests = 1024
});

var ws = provider.GetRequiredService<SolanaWsClient>();
await ws.ConnectAsync(new Uri("wss://api.mainnet-beta.solana.com"));
```

> The examples below assume an injected/resolved `SolanaRpcClient rpc` and, where relevant, a connected
> `SolanaWsClient ws`.

## Upgrading from 4.x

SolSharp 5.0.0 continues to target .NET 10. Transaction and block reads still advertise
`maxSupportedTransactionVersion: 1` by default. Review these changes before rebuilding and signing:

- **V1 limits.** `MessageV1.MaxAccounts` changes from **64 to 255**, matching the one-byte wire count.
  Recompile consumers because C# constants are inlined. Wire validation and building alone do not
  establish cluster admission. Opt into `SetV1AdmissionOptions` before building, or call
  `MessageV1.ValidateForSubmission` / `Transaction.ValidateV1ForSubmission`. Supply
  `TransactionAdmissionOptionsV1` from known target-cluster feature settings: 64 accounts by default,
  96 with its feature active, or 128 with both account-limit features active. The 128-account feature
  is a development contract. All submission checks retain the 4,096-byte ceiling including every
  required signature slot; 128 inline keys cannot fit that budget. See the [V1 recipe](#simd-0385-v1-transactions).
- **Loader V3 bytes and flags.** Existing method signatures remain, but `closeBuffer: false` on
  deploy/upgrade and `tombstone: true` on close now throw `ArgumentException`. The canonical
  loader-v3-interface 9.0.0 payload has no trailing flag: deploy is the four-byte discriminator
  `02 00 00 00` plus an eight-byte little-endian maximum program length (**12 bytes**); upgrade is
  `03 00 00 00` and close is `05 00 00 00` (**4 bytes** each). Previously these builders appended
  one flag byte. Check the target loader, update stored byte expectations, and rebuild and resign
  affected transactions. Plan buffer lifetime around its mandatory drain behavior; see
  [native programs](#native-programs-and-account-state).
- **Vote account metas.** `VoteProgram.DepositDelegatorRewards` now emits, in order, the writable vote
  account, writable source signer, and read-only System Program. Rebuild and resign affected
  transactions; Agave 4.5.0 still rejects this operation at runtime, so the corrected layout does not
  establish availability on a cluster.
- **Mnemonic recovery.** Standard BIP-39 imports still require NFKD. They now throw
  `PlatformNotSupportedException` for non-ASCII mnemonic or passphrase input when normalization is
  unavailable, including invariant globalization; ASCII imports continue to work. Enable runtime
  globalization for standard Unicode imports. Only for a wallet originally derived from raw UTF-8,
  explicitly use the `WithoutNormalization` methods with the original phrase, passphrase, whitespace,
  and path. Verify the recovered public key against a trusted existing address before use; never
  fall back automatically. Both policies reject malformed UTF-16. See [wallet recovery](#keys-and-wallets).
- **Confirmation and deadlines.** Both HTTP send-and-confirm methods reject invalid commitment or
  timeout values before sending; a pre-cancelled call sends nothing. Status responses must contain
  exactly one entry per requested signature, using null for an unknown signature; malformed counts
  throw `System.Text.Json.JsonException`. Keep the original signature when a send times out or is
  cancelled, and check its outcome before another transfer. The new block-height helpers distinguish
  observed expiry from timeout, cancellation, on-chain failure, and unavailable history; use the
  exact signed blockhash's last valid height. See [confirmation](#confirming-a-transaction).
  HTTP client and total resilience deadlines now cover response-body reads, and WebSocket
  subscription deadlines cover queueing, sending, and acknowledgement. These deadlines remain
  separate from the confirmation wait; see [HTTP configuration](#rate-limits-custom-endpoints-and-headers)
  and [WebSocket subscriptions](#websocket-subscriptions).

## Upgrading from 3.x

SolSharp 4.0 changes the transaction versions accepted by default:

| API | 3.x default | 4.0 default |
| --- | --- | --- |
| Ordinary raw/parsed transaction reads and block reads/subscriptions | `maxSupportedTransactionVersion: 0` | `maxSupportedTransactionVersion: 1` |
| `GetTransactionOptions`, `GetBlockOptions`, `BlockSubscriptionOptions` | `MaxSupportedTransactionVersion = null` (field omitted) | `MaxSupportedTransactionVersion = 1` |

Ordinary reads can now return V1 transactions. `Transaction.Deserialize` handles their bytes, and parsed
messages expose resource limits and the total priority fee through `Message.TransactionConfig`.
Applications with their own transaction decoders must support V1 or explicitly keep a legacy/v0 ceiling:

```csharp
var transaction = await rpc.GetTransactionWithMaxVersionAsync(signature, 0);
var parsedTransaction = await rpc.GetParsedTransactionWithMaxVersionAsync(signature, 0);
var parsedBlock = await rpc.GetParsedBlockWithMaxVersionAsync(slot, 0);
var blocks = await ws.SubscribeParsedBlocksWithMaxVersionAsync(0);
```

The version ceiling is not a filter: a transaction-bearing response that includes an unsupported version
fails rather than removing that transaction. Agave does not check transaction versions for signatures-only
responses, including `GetBlockAsync` and `SubscribeBlocksAsync`; those methods do not exclude V1 signatures.

For the full options, `0` accepts legacy/v0. Explicit `null` omits the field, retaining the node's
legacy-only default when transaction data is returned. Base58 and binary cannot be combined with a V1
ceiling, even when the requested transaction itself is legacy. Preserve a base58 configuration explicitly:

```csharp
var base58Transaction = await rpc.GetTransactionWithOptionsAsync(
    signature,
    new GetTransactionOptions
    {
        Encoding = RpcTransactionEncoding.Base58,
        MaxSupportedTransactionVersion = 0
    });
```

Use `RpcTransactionEncoding.Base64`, `Json`, or `JsonParsed` when accepting V1. The same encoding/version
rules apply to `GetBlockOptions` and `BlockSubscriptionOptions`.

The new transaction/status freshness options are optional and require node support. Existing
`GetSignatureStatusesAsync` calls retain their processed-bank behavior. See
[transaction history and block reads](#walking-an-addresss-history-or-a-whole-block) for `MinContextSlot`
and `GetSignatureStatusesWithOptionsAsync` examples. Building and sending V1 remains explicit through
`BuildV1`; the [V1 guide](#simd-0385-v1-transactions) explains its resource limits and cluster support.

## Node compatibility

The original parity pins and the newer contracts covered by SolSharp 5.0.0 are listed in
[RUST_PARITY.md](RUST_PARITY.md). Examples describe client request/response behavior, not proof
that a provider enables a method or a program accepts an instruction.

Agave 4.5.0 deprecates six scan RPCs: `getProgramAccounts`, `getLargestAccounts`, `getSupply`,
`getTokenLargestAccounts`, `getTokenAccountsByOwner`, and `getTokenAccountsByDelegate`. The audited
Agave 5.0 development snapshot removes them. Their SolSharp methods, including options/context
variants, remain available for older endpoints; choose a provider supporting the required calls and
handle an unsupported-method `RpcException`. An SDK method cannot replace a server-side index.

`getVatActiveSetRankMap`, vote-account leader-schedule keys, compiled simulation inner instructions,
and WebSocket data slices require a supporting node. Older nodes may ignore new configuration fields;
a successful request alone does not establish that the node applied them. `voteSubscribe` and the
`allWithVotes` logs alias have separate [version caveats](#websocket-subscriptions).

Optimized ATA instructions require the deployed p-ATA implementation; compact Stake lists require a
compatible Stake processor. Vote V5 and the 128-account V1 feature are development contracts. None of
these examples assumes their activation on a particular cluster.

## Keys and wallets

`Keypair` is the local signer. It holds only the 32-byte seed and zeroes it on `Dispose`, so wrap it in `using`.

```csharp
using SolSharp.Wallet;
using SolSharp.Core.Primitives;

// Generate a fresh key.
using var wallet = Keypair.Generate();
Console.WriteLine(wallet.PublicKey);            // base58

// Load an existing key — Parse auto-detects the format:
using var fromIdJson  = Keypair.Parse(File.ReadAllText("id.json")); // solana-keygen JSON array
using var fromPhantom = Keypair.Parse(base58Export);                // wallet export (base58)
using var fromHex     = Keypair.Parse("0x9d61b19d…");               // hex, 0x optional
using var fromBase64  = Keypair.Parse("nWGxne/9WmC…");              // base64

// Or be explicit about the format — each string form takes a 32-byte seed or a 64-byte secret key:
using var k1 = Keypair.FromBase58String(base58Export);
using var k2 = Keypair.FromSecretKey(sixtyFourBytes);   // 32-byte seed + 32-byte public key
using var k3 = Keypair.FromJsonArray(idJsonText);       // the solana-keygen id.json array
using var k4 = Keypair.FromHexString("0x9d61b19d…");    // 0x optional
using var k5 = Keypair.FromBase64String(base64Secret);
using var k6 = Keypair.FromSeed(thirtyTwoBytes);        // just the 32-byte seed
```

Export only when another trusted tool needs the secret. `ToBytes` returns the Solana/Rust SDK
64-byte form (seed followed by public key), while `ToJsonArray` matches `solana-keygen id.json` and
`ToBase58String` matches common wallet exports. Byte arrays can and should be cleared; strings cannot:

```csharp
using System.Security.Cryptography;
using System.Text;

byte[] secretKey = wallet.ToBytes();
try
{
    // Keep plaintext key files outside the repository and restrict them to the current user.
    var keyDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "solana");
    Directory.CreateDirectory(keyDirectory);
    var keyPath = Path.Combine(keyDirectory, "id.json");
    var fileOptions = new FileStreamOptions
    {
        Mode = FileMode.CreateNew, // refuses to overwrite a file or follow an existing id.json symlink
        Access = FileAccess.Write,
        Share = FileShare.None
    };
    if (!OperatingSystem.IsWindows())
        fileOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    using (var keyFile = new FileStream(keyPath, fileOptions))
    using (var writer = new StreamWriter(keyFile, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
        writer.Write(wallet.ToJsonArray());

    using var imported = Keypair.FromSecretKey(secretKey);
    Console.WriteLine(imported.PublicKey == wallet.PublicKey);
}
finally
{
    CryptographicOperations.ZeroMemory(secretKey);
}
```

`ToSeedBytes` exports only the 32-byte Ed25519 seed. Prefer byte APIs over the base58/JSON string
forms whenever possible, and never log or commit any exported value.

Import a wallet from a BIP-39 mnemonic. Two schemes exist in the wild — pick the one your source wallet
uses:

```csharp
// First 32 bytes of the normalized BIP-39 seed, without a derivation path:
using var cli = Keypair.FromMnemonic("abandon abandon … about");

// Phantom / Solflare style (SLIP-0010, m/44'/501'/account'/0'):
using var account0 = Keypair.FromMnemonicAtPath("abandon abandon … about", "m/44'/501'/0'/0'");
using var account1 = Keypair.FromMnemonicAtPath("abandon abandon … about", "m/44'/501'/1'/0'");
```

The building blocks are public too: `Bip39.ToSeed(mnemonic, passphrase)` and
`Slip10.DeriveEd25519(seed, path)`. SLIP-0010 path segments use canonical ASCII digits followed by
`'`; signs, whitespace, embedded NULs and non-hardened segments are rejected.

**Standard and historical wallet recovery.** Standard imports require NFKD
normalization for the mnemonic and passphrase. If either contains non-ASCII characters and the
runtime cannot normalize them, the standard methods throw `PlatformNotSupportedException` before
deriving a key. This includes apps built with `InvariantGlobalization=true`. ASCII inputs still work.
Enable globalization in the consuming app and provide the platform's globalization data to use
standard Unicode imports. Rebuild a native app after changing its globalization settings.

Both import modes reject malformed UTF-16. A wallet created with an older SolSharp version in
invariant mode may have used the original UTF-8 bytes even through the standard methods.
Do not automatically fall back to raw recovery after an error.
Only when the original wallet used unnormalized UTF-8 bytes, select
`FromMnemonicWithoutNormalization` or `FromMnemonicAtPathWithoutNormalization` explicitly. Preserve
the original phrase, passphrase, whitespace, and derivation path; normalization can select a different
key. Confirm the recovered public key against a trusted existing address before using it:

```csharp
static PublicKey RecoverHistoricalWallet(
    string originalMnemonic,
    string originalPassphrase,
    string originalPath,
    PublicKey expectedPublicKey)
{
    using var recovered = Keypair.FromMnemonicAtPathWithoutNormalization(
        originalMnemonic, originalPath, originalPassphrase);
    if (recovered.PublicKey != expectedPublicKey)
        throw new InvalidOperationException("Recovered key does not match the expected wallet.");

    return recovered.PublicKey;
}
```

For a historical wallet without path derivation, call
`Keypair.FromMnemonicWithoutNormalization(originalMnemonic, originalPassphrase)` instead.
`Bip39.ToSeedWithoutNormalization` exposes the corresponding 64-byte seed; clear that byte array
after use just as with `Bip39.ToSeed`. Recovery never silently tries both policies.

Sign and verify with either the compatibility byte-array API or the typed 64-byte `Signature` value:

```csharp
byte[] message = System.Text.Encoding.UTF8.GetBytes("hello");
byte[] signatureBytes = wallet.Sign(message);
Signature signature = wallet.SignSignature(message);

bool ok = signature.Verify(wallet.PublicKey, message);   // Wallet's Ed25519 verification policy
bool same = wallet.PublicKey.Verify(message, signature); // equivalent Wallet extension
```

Verification uses Bouncy Castle plus an additional small-order signature-point rejection. It interoperates
for ordinary signatures but is not a consensus-acceptance predicate for pathological point encodings; the
exact pinned `verify_dalek` difference is recorded in `docs/RUST_PARITY.md`. `Signature.Parse` / `TryParse`
use the base58 form returned by Solana RPC, while `ToBytes` and `CopyTo` expose its exact 64 bytes.

**Verify several independent messages.** `Signature.VerifyAll` applies the same Wallet
verification policy to each tuple, in order, and stops at the first rejection. An empty span succeeds.
It is an individual-verification convenience, with no native cryptographic batch acceleration and no
SIMD-0376 verification mode:

```csharp
using var firstSigner = Keypair.Generate();
using var secondSigner = Keypair.Generate();
byte[] firstMessage = "approve account A"u8.ToArray();
byte[] secondMessage = "approve account B"u8.ToArray();

(Signature Signature, PublicKey PublicKey, ReadOnlyMemory<byte> Message)[] checks =
[
    (firstSigner.SignSignature(firstMessage), firstSigner.PublicKey, firstMessage),
    (secondSigner.SignSignature(secondMessage), secondSigner.PublicKey, secondMessage)
];

bool allValid = Signature.VerifyAll(checks);
Console.WriteLine(allValid);
```

Keep the message buffers unchanged during the call. For transaction signer slots, continue using
`Transaction.VerifySignatures` or `VerifySignaturesWithResults`.

Current Vote v2/v4 contracts use the pinned minimal-public-key-size BLS12-381 proof-of-possession
scheme. Derive the BLS key from high-entropy input key material (or from an existing signer), bind its
proof to the vote account, and pass only validated typed values to the Vote builder:

```csharp
using SolSharp.Programs;
using SolSharp.Wallet;

using var bls = BlsKeypair.Derive(blsInputKeyMaterial); // at least 32 high-entropy bytes
BlsProofOfPossession proof = bls.CreateVoteProofOfPossession(voteAccount);

var initialize = new VoteInitializeV2(
    node,
    authorizedVoter,
    bls.PublicKey,
    proof,
    authorizedWithdrawer,
    inflationRewardsCommissionBps: 500,
    blockRevenueCommissionBps: 500);

Instruction initializeVote = VoteProgram.InitializeAccountV2(
    voteAccount,
    initialize,
    inflationRewardsCollector,
    blockRevenueCollector);
```

Like the pinned Rust SDK, a raw `BlsPublicKey` can validate a proof but cannot verify signatures directly.
Call `BlsKeypair.Verify` for a locally derived key, or verify the proof with
`VerifyAndWrapProofOfPossession` and call `BlsPopVerifiedPublicKey.Verify`. This keeps signer attribution and
aggregation behind an explicit proof-of-possession boundary.

Same-message aggregation requires proof-of-possession provenance before any public key can enter the
aggregate. The typed wrapper makes the rogue-key check explicit at the API boundary:

```csharp
using SolSharp.Wallet;

using var firstBlsSigner = BlsKeypair.Derive(firstInputKeyMaterial);
using var secondBlsSigner = BlsKeypair.Derive(secondInputKeyMaterial);

ReadOnlySpan<byte> registryPayload = "validator-registry"u8;
var firstVerifiedKey = firstBlsSigner.PublicKey.VerifyAndWrapProofOfPossession(
    firstBlsSigner.CreateProofOfPossession(registryPayload),
    registryPayload);
var secondVerifiedKey = secondBlsSigner.PublicKey.VerifyAndWrapProofOfPossession(
    secondBlsSigner.CreateProofOfPossession(registryPayload),
    registryPayload);

ReadOnlySpan<byte> sharedMessage = "shared vote payload"u8;
var aggregateKey = BlsAggregatePublicKey.Aggregate([firstVerifiedKey, secondVerifiedKey]);
var aggregateSignature = BlsSignature.Aggregate(
    [firstBlsSigner.Sign(sharedMessage), secondBlsSigner.Sign(sharedMessage)]);

bool aggregateIsValid = aggregateKey.Verify(aggregateSignature, sharedMessage);
```

This API is deliberately for one shared message. SolSharp does not expose the pinned SDK's
consensus-oriented distinct-message screening helper as a general application-security primitive.

`BlsKeypair.ToBytes` / `FromBytes` and `ToJsonUtf8Bytes` / `FromJsonArray(ReadOnlySpan<byte>)` use the
pinned Rust 128-byte keypair form. Both byte exports contain the secret: clear them after use. String
`ToJsonArray` / `FromJsonArray(string)` remain available for interoperability, but immutable .NET strings
cannot be zeroed and should not be the default. Compressed public keys, signatures, and proofs use strict,
fixed-length base64 text. The native BLS backend ships for `linux-x64`, `linux-arm64`, `osx-x64`,
`osx-arm64`, and `win-x64`; other RIDs must not call BLS APIs.

For an air-gapped, hardware, or remote signing flow, wrap a signature obtained elsewhere in `Presigner`.
It re-verifies the public key and exact message on every signing request, so a signature for a different
transaction cannot be attached accidentally. `NullSigner` is the matching all-zero placeholder for an
absent required signer:

```csharp
Signature externalSignature = Signature.Parse(base58SignatureFromHardwareWallet);
var external = new Presigner(externalPublicKey, externalSignature);
byte[] verifiedBytes = external.Sign(serializedMessage); // throws if key/message/signature do not match

var absent = new NullSigner(cosignerPublicKey);
byte[] placeholder = absent.Sign(serializedMessage);      // exactly 64 zero bytes
```

Public keys on their own:

```csharp
var mint = PublicKey.Parse("EPjFWdd5AufqSSqeM2qN1xzybapC8G4wEGGkZwyTDt1v");
if (PublicKey.TryParse(userInput, out var key))
    Console.WriteLine(key);

byte[] raw = mint.ToBytes();   // 32 bytes
```

Blockhashes and message hashes use the distinct 32-byte `Hash` value, with the same base58 and copy APIs.
String overloads remain available for compatibility:

```csharp
Hash recentBlockhash = Hash.Parse((await rpc.GetLatestBlockhashAsync()).Blockhash);

var message = new TransactionBuilder()
    .SetRecentBlockhash(recentBlockhash)
    .SetFeePayer(wallet.PublicKey)
    .AddInstruction(SystemProgram.Transfer(wallet.PublicKey, recipient, lamports))
    .BuildMessage();
```

## Signed off-chain messages

`OffchainMessage` implements the pinned Solana SDK's version-0 domain and wire format for signing a
human-readable payload without constructing a transaction. The signed bytes are domain-separated from
transaction messages and grant no on-chain authority by themselves:

```csharp
using SolSharp.Wallet;

using var signer = Keypair.Generate();
var message = OffchainMessage.Create("Approve login for example.com");

Signature signature = message.Sign(signer);
byte[] wire = message.Serialize();

var received = OffchainMessage.Deserialize(wire);
bool authentic = received.Verify(signer.PublicKey, signature);
Console.WriteLine($"{received.Format}: {authentic}");
```

The canonical format is selected automatically: printable ASCII up to the ledger-sized limit, bounded
UTF-8 at that limit, or extended UTF-8 up to the version-0 `ushort` wire maximum. Empty payloads,
invalid UTF-8, mismatched declared lengths, unknown versions/formats, and payloads that do not satisfy
their declared format are rejected before signing or verification.

## SOL and lamports

```csharp
using SolSharp.Core;

ulong lamports = SolanaUnits.SolToLamports(1.5m);     // 1_500_000_000
decimal sol    = SolanaUnits.LamportsToSol(2_000_000_000);  // 2.0
ulong perSol   = SolanaUnits.LamportsPerSol;          // 1_000_000_000
```

## Reading accounts

```csharp
using SolSharp.Core.Primitives;
using SolSharp.Rpc;
using SolSharp.Rpc.Models;

var account = PublicKey.Parse("…");

ulong lamports = await rpc.GetBalanceAsync(account);

var info = await rpc.GetAccountInfoAsync(account);
if (info is not null)
{
    Console.WriteLine($"owner:    {info.Owner}");
    Console.WriteLine($"lamports: {info.Lamports}");
    Console.WriteLine($"data:     {info.Data.Length} bytes"); // already base64-decoded
    Console.WriteLine($"full size: {info.Space} bytes");     // still the full size when DataSlice was used
}

// Several at once (order preserved; missing accounts come back null):
IReadOnlyList<AccountInfo?> many = await rpc.GetMultipleAccountsAsync([accountA, accountB]);

// Fetch only a slice of a large account (e.g. the first 8 bytes, an Anchor discriminator):
var head = await rpc.GetAccountInfoAsync(account, dataSlice: new DataSlice(0, 8));

// The convenient base64 path can also preserve the response context and protect the read
// from being evaluated before a known slot:
var contextual = await rpc.GetAccountInfoWithContextAsync(
    account,
    new GetAccountInfoOptions
    {
        Commitment = Commitment.Confirmed,
        DataSlice = new DataSlice(0, 8),
        MinContextSlot = lastObservedSlot
    });
Console.WriteLine($"evaluated at slot {contextual.Context.Slot}");

// The exact path preserves every upstream account-data branch, including base58,
// base64+zstd and jsonParsed (whose unknown-program fallback is a base64 tuple):
var exactResponse = await rpc.GetAccountInfoWithOptionsAndContextAsync(
    account,
    new RpcAccountInfoOptions
    {
        Encoding = RpcAccountEncoding.JsonParsed,
        Commitment = Commitment.Confirmed,
        MinContextSlot = lastObservedSlot
    });
var exact = exactResponse.Value;
Console.WriteLine($"exact branch evaluated at slot {exactResponse.Context.Slot}");

if (exact?.Data is RpcAccountData.Parsed parsed)
    Console.WriteLine($"{parsed.Program}: {parsed.Value}");
else if (exact?.Data is RpcAccountData.Encoded encoded)
    Console.WriteLine($"fallback encoding: {encoded.Encoding}");
else if (exact?.Data is RpcAccountData.LegacyBinary legacy)
    Console.WriteLine($"legacy base58: {legacy.EncodedData}");
```

Use `GetAccountInfoWithOptionsAsync` when the exact data branch matters but the context does not. The
multiple-account, program-account, owner-filter, and delegate-filter exact reads follow the same naming:
their `WithOptionsAsync` variants return values directly, while `WithOptionsAndContextAsync` preserves
the upstream `{ context, value }` wrapper.

`GetProgramAccountsAsync` scans every account a program owns, narrowed by the full upstream filter union, and
takes the same `DataSlice` (via `GetProgramAccountsOptions.DataSlice`) to trim large result sets:

```csharp
using SolSharp.Core.Constants;
using SolSharp.Core.Primitives;
using SolSharp.Rpc;

var programId = PublicKey.Parse(SolanaProgramIds.TokenProgram);
var mintBytesBase58 = PublicKey.Parse(Mints.WrappedSol).ToString();
var ownerBytesBase64 = Convert.ToBase64String(
    PublicKey.Parse(SolanaProgramIds.SystemProgram).ToBytes());

var accounts = await rpc.GetProgramAccountsAsync(
    programId,
    new GetProgramAccountsOptions
    {
        Filters =
        [
            AccountFilter.DataSize(165),
            AccountFilter.MemoryCompareBase58(0, mintBytesBase58),
            AccountFilter.MemoryCompareBase64(32, ownerBytesBase64),
            AccountFilter.TokenAccountState()
        ]
    });

// Preserve the response context and ask the node to order results by public key:
var contextualAccounts = await rpc.GetProgramAccountsWithContextAsync(
    programId,
    new GetProgramAccountsOptions
    {
        Filters = [AccountFilter.DataSize(165)],
        DataSlice = new DataSlice(0, 32),
        MinContextSlot = lastObservedSlot,
        SortResults = true
    });
```

For a program that uses Anchor / Borsh layout, pair `getAccountInfo` with Core's `BorshReader`:

```csharp
using SolSharp.Core.Encoding;

var info = await rpc.GetAccountInfoAsync(account)
    ?? throw new InvalidOperationException("account not found");
var (authority, owner, initialized) = DecodeAccount(info.Data);

static (ulong Authority, PublicKey Owner, bool Initialized) DecodeAccount(ReadOnlySpan<byte> data)
{
    var reader = new BorshReader(data);
    reader.Skip(8);                   // Anchor 8-byte discriminator
    return (reader.ReadU64(), reader.ReadPublicKey(), reader.ReadBool());
}
```

`BorshWriter` is the inverse — build Anchor / Borsh instruction data (an 8-byte discriminator, then the args):

```csharp
var writer = new BorshWriter();
writer.WriteBytes(discriminator);     // 8-byte Anchor method discriminator
writer.WriteU64(amount);
writer.WriteOption(true);
writer.WritePublicKey(authority);
byte[] data = writer.ToArray();       // feed to new Instruction { ..., Data = data }
```

## SPL token accounts and mints

SolSharp decodes the SPL Token `Pack` layout into typed records.

```csharp
using SolSharp.Core.Constants;
using SolSharp.Core.Primitives;
using SolSharp.Rpc;
using SolSharp.Rpc.Models;

var usdc = PublicKey.Parse("EPjFWdd5AufqSSqeM2qN1xzybapC8G4wEGGkZwyTDt1v");

var mint = await rpc.GetMintAsync(usdc);
if (mint is not null)
{
    Console.WriteLine($"decimals: {mint.Decimals}");
    Console.WriteLine($"supply:   {mint.Supply}");
    Console.WriteLine($"mintAuthority: {mint.MintAuthority}");   // null if fixed supply
}

// A specific token account:
var tokenAccount = await rpc.GetTokenAccountAsync(someTokenAccount);
if (tokenAccount is not null)
{
    Console.WriteLine($"owner:  {tokenAccount.Owner}");
    Console.WriteLine($"mint:   {tokenAccount.Mint}");
    Console.WriteLine($"amount: {tokenAccount.Amount}");   // base units
    Console.WriteLine($"frozen: {tokenAccount.IsFrozen}");
}

// All of an owner's accounts for a given mint:
var owned = await rpc.GetTokenAccountsByOwnerAsync(owner, usdc);
foreach (var entry in owned)
{
    var decoded = TokenAccount.Decode(entry.Account.Data);  // SolSharp.Rpc.Models
    Console.WriteLine($"{entry.PublicKey}: {decoded!.Amount}");
}

// Same shape for accounts approved to a delegate:
var delegated = await rpc.GetTokenAccountsByDelegateAsync(delegateKey, usdc);

// Or scan every classic-Token account owned by the wallet, without fixing one mint:
var everyClassicTokenAccount = await rpc.GetTokenAccountsByOwnerWithFilterAsync(
    owner,
    TokenAccountsFilter.ByProgramId(PublicKey.Parse(SolanaProgramIds.TokenProgram)));

// The mint's total supply as a UI amount:
var supply = await rpc.GetTokenSupplyAsync(usdc);
Console.WriteLine($"{supply.UiAmountString} ({supply.Decimals} decimals)");

// One account's balance without decoding it, and a mint's 20 largest holders:
var balance = await rpc.GetTokenAccountBalanceAsync(someTokenAccount);
var holders = await rpc.GetTokenLargestAccountsAsync(usdc);
foreach (var holder in holders)
    Console.WriteLine($"{holder.Address}: {holder.UiAmountString}");
```

**Token-2022 extensions.** An extended Token-2022 mint or account carries TLV entries after its base
layout. Decode them alongside the base state:

```csharp
using SolSharp.Rpc.Models.Token2022;

var info = await rpc.GetAccountInfoAsync(mintAddress)
    ?? throw new InvalidOperationException("mint not found");
if (info.Owner != PublicKey.Parse(SolanaProgramIds.Token2022Program) || info.Executable)
    throw new InvalidOperationException("Expected a Token-2022 mint account.");

var mint = Mint.Decode(info.Data)
    ?? throw new FormatException("Malformed mint state.");
var extensions = TokenExtensionSet.DecodeMint(info.Data)
    ?? throw new FormatException("Malformed mint extension section.");

if (extensions.GetTransferFeeConfig() is { } fee)
    Console.WriteLine($"transfer fee: {fee.GetEpochFee(currentEpoch).BasisPoints} bps");

var symbol = extensions.GetTokenMetadata()?.Symbol;      // in-mint metadata, when present
```

`DecodeAccount` handles a token account's extension section alongside `TokenAccount.Decode`. A null
container means invalid layout. Typed getters are nullable: absence and a malformed value can both
produce null, so a getter is not an account-ownership or complete semantic-validity check. The raw
`Extensions` list and `Find(ExtensionType)` remain available, including unrecognized tags.

**Complete fixed extension views.** In addition to the existing fee, authority, default
state, memo, and metadata getters, SolSharp exposes:

| State | Typed getters on `TokenExtensionSet` |
| --- | --- |
| Interest and UI scaling | `GetInterestBearingConfig`, `GetScaledUiAmountConfig` |
| CPI guard and hooks | `GetCpiGuard`, `GetTransferHook`, `GetTransferHookAccount` |
| Group pointers | `GetGroupPointer`, `GetGroupMemberPointer` |
| Pause and burn controls | `GetPausableConfig`, `GetPermissionedBurnConfig` |
| Confidential mint/account/fees | `GetConfidentialTransferMint`, `GetConfidentialTransferAccount`, `GetConfidentialTransferFeeConfig`, `GetConfidentialTransferFeeAmount`, `GetConfidentialMintBurn` |

For example, inspect policies without interpreting confidential ciphertexts:

```csharp
using SolSharp.Rpc.Models.Token2022;

var tokenInfo = await rpc.GetAccountInfoAsync(someTokenAccount)
    ?? throw new InvalidOperationException("token account not found");
if (tokenInfo.Owner != PublicKey.Parse(SolanaProgramIds.Token2022Program) || tokenInfo.Executable)
    throw new InvalidOperationException("Expected a Token-2022 token account.");
var accountExtensions = TokenExtensionSet.DecodeAccount(tokenInfo.Data)
    ?? throw new FormatException("Malformed token-account extension section.");

Console.WriteLine($"hook program: {extensions.GetTransferHook()?.ProgramId}");
Console.WriteLine($"paused: {extensions.GetPausableConfig()?.Paused}");
Console.WriteLine($"CPI guard: {accountExtensions.GetCpiGuard()?.LockCpi}");
if (accountExtensions.GetConfidentialTransferAccount() is { } confidential)
    Console.WriteLine($"approved={confidential.Approved}, pending credits={confidential.PendingBalanceCreditCounter}");
```

Encryption keys and ciphertexts in these views are opaque POD bytes. Decoding them does not verify a
proof, decrypt a balance, or establish that a mint/account configuration is executable. Token group and
member values also have the existing `TokenGroupState.Decode` and `TokenGroupMemberState.Decode`
Programs decoders; zero-length marker extensions can be tested with `Has`.

**Account sizing.** Calculate fixed extension allocations locally, or infer required
account extensions from complete initialized mint bytes:

```csharp
int mintSize = Token2022Program.CalculateMintSize(
    [Token2022ExtensionType.TransferFeeConfig, Token2022ExtensionType.MetadataPointer]);
int explicitAccountSize = Token2022Program.CalculateTokenAccountSize(
    [Token2022ExtensionType.ImmutableOwner, Token2022ExtensionType.TransferFeeAmount]);
int requiredAccountSize = Token2022Program.CalculateTokenAccountSize(
    info.Data, [Token2022ExtensionType.ImmutableOwner]);
int feeValueSize = Token2022Program.GetExtensionDataLength(Token2022ExtensionType.TransferFeeConfig);
Console.WriteLine($"mint={mintSize}, explicit account={explicitAccountSize}, required account={requiredAccountSize}, fee value={feeValueSize}");
```

The helpers deduplicate types and include padding, the account-type byte, and TLV headers. Explicit
type lists reject a mint/account type mismatch; fixed mint sizing rejects variable-length
`TokenMetadata`. The mint-byte overload follows the upstream TLV type walk to infer required account
extensions; it does not validate every mint extension's value. Include any extra account extensions,
such as ATA `ImmutableOwner`, before using a size hint or funding rent.

**Local fee and display calculations.** Select the schedule for the transfer epoch,
then calculate the charged fee, received amount, or smallest gross amount for a required net amount:

```csharp
var feeConfig = extensions.GetTransferFeeConfig()
    ?? throw new InvalidOperationException("Mint has no usable transfer-fee configuration.");
ulong epoch = (await rpc.GetEpochInfoAsync()).Epoch;
var schedule = feeConfig.GetEpochFee(epoch);
ulong gross = 1_000_000;
ulong feeAmount = schedule.CalculateFee(gross)
    ?? throw new OverflowException("Fee cannot be represented.");
ulong net = schedule.CalculatePostFeeAmount(gross)
    ?? throw new OverflowException("Net amount cannot be represented.");
ulong grossForNet = schedule.CalculatePreFeeAmount(net)
    ?? throw new OverflowException("Required gross amount cannot be represented.");
ulong inverseFee = feeConfig.CalculateInverseEpochFee(epoch, net)
    ?? throw new OverflowException("Inverse fee cannot be represented.");
Console.WriteLine($"gross={gross}, fee={feeAmount}, net={net}, minimum gross={grossForNet}, inverse fee={inverseFee}");
```

`TransferFeeConfig.CalculateEpochFee(epoch, gross)` is the direct schedule-selecting equivalent.
Fees round up in raw token units and respect the configured cap; inverse calculations can return null
on invalid rates or overflow. Rounding can make the smallest suitable gross amount differ from the
original gross amount. Recheck the epoch and configuration before constructing a checked transfer.

Interest-bearing and scaled-UI mints expose their own conversion rules. Pass the mint's decimals and
an explicit Unix timestamp, preferably from the same chain observation used by the application:

```csharp
ulong rawAmount = 1_000_000;
long timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
if (extensions.GetInterestBearingConfig() is { } interest)
{
    string? display = interest.AmountToUiAmount(rawAmount, mint.Decimals, timestamp);
    if (display is not null && interest.TryUiAmountToAmount(display, mint.Decimals, timestamp, out var recovered))
        Console.WriteLine($"interest display={display}, recovered={recovered}, average rate={interest.TimeWeightedAverageRate(timestamp)}");
}
if (extensions.GetScaledUiAmountConfig() is { } scaled)
{
    string display = scaled.AmountToUiAmount(rawAmount, mint.Decimals, timestamp);
    if (scaled.TryUiAmountToAmount(display, mint.Decimals, timestamp, out var recovered))
        Console.WriteLine($"scaled display={display}, recovered={recovered}");
}
```

These are upstream floating-point display conversions, not exact balance accounting: interest parsing
rounds to the nearest raw unit, while scaled-UI parsing truncates. A formatted display value need not
round-trip to the original raw amount. Check nullable/`Try` results and preserve integer base units for
transaction amounts.

## Sending your first transaction

Transfer SOL end-to-end: fetch a blockhash, build, sign, send, and wait for confirmation.

```csharp
using SolSharp.Core;
using SolSharp.Core.Primitives;
using SolSharp.Programs;
using SolSharp.Wallet;

using var payer = Keypair.Parse(secret);
var recipient = PublicKey.Parse("…");

var blockhash = (await rpc.GetLatestBlockhashAsync()).Blockhash;

var tx = new TransactionBuilder()
    .SetRecentBlockhash(blockhash)
    .AddInstruction(SystemProgram.Transfer(payer.PublicKey, recipient, SolanaUnits.SolToLamports(0.01m)))
    .Build(payer);   // the first signer becomes the fee payer unless SetFeePayer was called

// Send and wait; throws TransactionFailedException if it lands but errors on-chain.
string signature = await rpc.SendAndConfirmTransactionAsync(tx.Serialize());
Console.WriteLine(signature);
```

Fire-and-forget instead of waiting:

```csharp
string signature = await rpc.SendTransactionAsync(tx.Serialize());
```

`SendTransactionOptions` tunes the submission (`SkipPreflight`, `PreflightCommitment`, `MaxRetries`,
`MinContextSlot`). Preflight runs at `confirmed` by default, matching `GetLatestBlockhashAsync` — on the
node's own `finalized` default a just-fetched blockhash may not exist yet, and preflight would report
`BlockhashNotFound` for a perfectly valid transaction.

Need devnet test funds first?

```csharp
await rpc.RequestAirdropWithOptionsAsync(
    payer.PublicKey,
    SolanaUnits.LamportsPerSol,
    new RequestAirdropOptions
    {
        Commitment = Commitment.Confirmed,
        RecentBlockhash = blockhash
    });
```

`SystemProgram` covers more than transfers: `CreateAccount(from, newAccount, lamports, space, owner)`,
`CreateAccountAllowPrefund` for an already funded destination, `TransferMany` for composable fan-out,
`Allocate` / `Assign`, the seed-derived variants (`CreateAccountWithSeed`, `AllocateWithSeed`,
`AssignWithSeed`, `TransferWithSeed`), and the durable-nonce instruction set
(see [Durable nonces](#durable-nonces)).

## Simulating before sending

Dry-run a transaction to read its logs and compute-unit cost without paying a fee.

```csharp
var sim = await rpc.SimulateTransactionAsync(
    tx.Serialize(),
    new SimulateTransactionOptions
    {
        Accounts = [payer.PublicKey],
        AccountsEncoding = RpcAccountEncoding.JsonParsed,
        InnerInstructions = true
    });

Console.WriteLine($"compute units: {sim.UnitsConsumed}");
foreach (var line in sim.Logs ?? [])
    Console.WriteLine(line);

if (sim.IsError)
    Console.WriteLine($"would fail: {sim.Err}");

Console.WriteLine($"fee: {sim.Fee}; loaded bytes: {sim.LoadedAccountsDataSize}");
Console.WriteLine($"returned accounts: {sim.Accounts?.Count ?? 0}");
Console.WriteLine($"CPI groups: {sim.InnerInstructions?.Count ?? 0}");
```

`SimulateTransactionOptions` controls the run (`SigVerify`, `ReplaceRecentBlockhash`, `Commitment`,
`MinContextSlot`, `Accounts`, `AccountsEncoding`, `InnerInstructions`). Account snapshots preserve the
node's exact base64, base64+zstd, or jsonParsed branch through `RpcAccountData`; like preflight, the simulation runs at `confirmed` by
default so a blockhash fetched with `GetLatestBlockhashAsync` is visible to it. When the node reports them,
the result also preserves replacement blockhashes, pre/post SOL and token balances, loaded addresses,
program return data, and cost details.

**Compiled CPI instructions.** On supporting nodes, request `Json` to retain numeric
program/account indexes instead of parsed instructions:

```csharp
var compiledSimulation = await rpc.SimulateTransactionAsync(
    tx.Serialize(),
    new SimulateTransactionOptions
    {
        InnerInstructions = true,
        InnerInstructionsEncoding = RpcTransactionEncoding.Json
    });
foreach (var group in compiledSimulation.CompiledInnerInstructions ?? [])
    foreach (var instruction in group.Instructions)
        Console.WriteLine($"outer={group.Index}, program index={instruction.ProgramIdIndex}, accounts={string.Join(",", instruction.Accounts)}, data={instruction.Data}");
```

`InnerInstructionsEncoding = null` keeps the node's `jsonParsed` default; explicit `JsonParsed` selects
that shape. Parsed results remain in `InnerInstructions`, compiled results in
`CompiledInnerInstructions`; a missing result remains null. Only `Json` and `JsonParsed` are valid
explicit choices, even when `InnerInstructions` is false. Both forms preserve CPI stack heights when
reported, and compiled instruction data stays base58 encoded.

## Priority fees (compute budget)

`ComputeBudgetProgram.SetPriorityFee` returns the unit-limit and unit-price instructions together; add them
alongside your other instructions.

```csharp
var tx = new TransactionBuilder()
    .SetRecentBlockhash(blockhash)
    .AddInstructions(ComputeBudgetProgram.SetPriorityFee(
        computeUnitLimit: 200_000,
        microLamportsPerComputeUnit: 50_000))
    .AddInstruction(SystemProgram.Transfer(payer.PublicKey, recipient, lamports))
    .Build(payer);
```

Or construct the two instructions individually and add them to your builder:

```csharp
Instruction unitLimit = ComputeBudgetProgram.SetComputeUnitLimit(200_000);
Instruction unitPrice = ComputeBudgetProgram.SetComputeUnitPrice(50_000); // micro-lamports per CU
```

Two more compute-budget knobs exist: `RequestHeapFrame(bytes)` requests a larger transaction heap (a
multiple of 1024, up to 256 KiB), and `SetLoadedAccountsDataSizeLimit(bytes)` caps the account data the
transaction may load, lowering its loaded-accounts cost.

Pick the price from data instead of guessing — recent per-slot priority fees, narrowed to the accounts
your transaction locks — and check the base fee of a compiled message:

```csharp
var fees = await rpc.GetRecentPrioritizationFeesAsync([payer.PublicKey, recipient]);
var suggested = fees.Max(f => f.Fee);       // micro-lamports per CU; take a max/percentile over ~150 slots

var baseFee = await rpc.GetFeeForMessageAsync(tx.Message.Serialize());  // lamports, or null when unavailable
bool blockhashIsValid = await rpc.IsBlockhashValidAsync(blockhash);
```

Agave 4.5.0 can return a fee even when the message's blockhash has expired. A non-null fee is not a
lifetime check: use `IsBlockhashValidAsync`, or retain `LastValidBlockHeight` and use
[expiry-aware confirmation](#confirming-a-transaction), before treating the transaction as submit-ready.

To price a transaction **before** signing it, compile just the message — `BuildMessage` / `BuildMessageV0`
skip the signers (set the fee payer explicitly):

```csharp
var message = new TransactionBuilder()
    .SetFeePayer(payer.PublicKey)
    .SetRecentBlockhash(blockhash)
    .AddInstruction(SystemProgram.Transfer(payer.PublicKey, recipient, lamports))
    .BuildMessage();               // or BuildMessageV0() with lookup tables set

var fee = await rpc.GetFeeForMessageAsync(message.Serialize());
```

## SPL token transfers

Token balances live in associated token accounts (ATAs). Derive them, optionally create the recipient's,
then transfer with `TransferChecked` (which verifies mint and decimals on-chain).

```csharp
var mint = PublicKey.Parse("…");
byte decimals = 6;

var source = AssociatedTokenAccount.GetAddress(payer.PublicKey, mint);
var destination = AssociatedTokenAccount.GetAddress(recipient, mint);

var tx = new TransactionBuilder()
    .SetRecentBlockhash(blockhash)
    // Create the recipient's ATA if it does not exist yet - a no-op when it already does.
    // (Plain Create would fail the transaction on an existing account.)
    .AddInstruction(AssociatedTokenAccount.CreateIdempotent(payer.PublicKey, recipient, mint))
    .AddInstruction(TokenProgram.TransferChecked(source, mint, destination, payer.PublicKey, 1_000_000, decimals))
    .Build(payer);

await rpc.SendAndConfirmTransactionAsync(tx.Serialize());
```

The supported builders include `Transfer` / `TransferChecked`, `MintTo` / `MintToChecked`,
`Burn` / `BurnChecked`, `Approve` / `ApproveChecked`, `Revoke`, `SetAuthority` (pick the authority with
`AuthorityType`; pass no new authority to remove it permanently), `FreezeAccount` / `ThawAccount`,
`InitializeMint`, `InitializeAccount`, `CloseAccount`, `SyncNative` — plus `AssociatedTokenAccount.Create`
and `CreateIdempotent`.

Authority-bearing builders also have SPL Multisig overloads. Pass the multisig account as `authority`
and the member public keys in the same order as their signer account metas; the multisig account itself
is deliberately not marked as a signer. SPL Token permits between 1 and 11 supplied member signers:

```csharp
var transfer = TokenProgram.TransferChecked(
    source,
    mint,
    destination,
    authority: multisigAccount,
    amount: 1_000_000,
    decimals: decimals,
    tokenProgram: null,
    multisigSigners: [memberA.PublicKey, memberB.PublicKey]);

var tx = new TransactionBuilder()
    .SetRecentBlockhash(blockhash)
    .AddInstruction(transfer)
    .Build(payer, memberA, memberB);
```

`AuthorityType` also carries the Token-2022 extension authorities (`TransferFeeConfig`, `CloseMint`,
`PermanentDelegate`, `MetadataPointer`, ...), valid when the instruction targets the Token-2022 program.
Passing one while targeting classic SPL Token is rejected before an invalid instruction can be built:

```csharp
using SolSharp.Core.Constants;

TokenProgram.SetAuthority(
    mint, currentAuthority, AuthorityType.TransferFeeConfig, newAuthority,
    tokenProgram: PublicKey.Parse(SolanaProgramIds.Token2022Program));
```

```csharp
TokenProgram.MintTo(mint, destination, mintAuthority, amount: 500_000);
TokenProgram.Burn(tokenAccount, mint, owner, amount: 100_000);
```

Every builder takes an optional `tokenProgram` to target **Token-2022** (the instruction layouts are shared):

```csharp
using SolSharp.Core.Constants;

var token2022 = PublicKey.Parse(SolanaProgramIds.Token2022Program);

var ix = TokenProgram.TransferChecked(source, mint, destination, owner, 1_000_000, decimals, token2022);
var ata = AssociatedTokenAccount.GetAddress(owner, mint, token2022);  // matching ATA derivation
```

`AssociatedTokenAccount.RecoverNested` moves tokens out of an accidentally nested ATA and closes the
nested account using the canonical owner/mint derivation; its owner mint must itself be the wallet's ATA.

**Optimized ATA forms.** `CreateWithArgs` supplies a derived bump and optional allocation
hint. The deployed ATA program must implement the optimized tag-3 interface: the legacy ATA processor
rejects it. The size hint does not replace checking the mint's required account extensions:

```csharp
int allocation = Token2022Program.CalculateTokenAccountSize(
    info.Data, [Token2022ExtensionType.ImmutableOwner]); // complete initialized Token-2022 mint bytes
Instruction createOptimized = AssociatedTokenAccount.CreateWithArgs(
    payer.PublicKey,
    recipient,
    mint,
    AssociatedTokenAccountCreateMode.Idempotent,
    accountLength: checked((uint)allocation),
    includeRentSysvar: true,
    tokenProgram: token2022);
Console.WriteLine(AssociatedTokenAccount.DecodeInstructionData(createOptimized.Data));
```

Use `Always` to fail when the ATA already exists. The default length hint is zero; classic Token
ignores the hint. The builder includes the optional rent sysvar by default. Check the target program
and runtime allocation limits before sending; ordinary `Create`/`CreateIdempotent` remain available.
For Token-2022 `Always`, a nonzero hint below 170 bytes or equal to the 355-byte multisig allocation
is rejected. `Idempotent` can succeed for an existing valid ATA regardless of its size hint; creating
a new account still requires a valid allocation.

Optimized recovery can select different token programs for the outer and nested mints and can carry
multisig signer accounts:

```csharp
var classicToken = PublicKey.Parse(SolanaProgramIds.TokenProgram);
Instruction recoverMixed = AssociatedTokenAccount.RecoverNestedWithTokenPrograms(
    payer.PublicKey, ownerMint, nestedMint, classicToken, token2022);
Instruction recoverMultisig = AssociatedTokenAccount.RecoverNestedWithTokenProgramsAndSigners(
    multisigAccount,
    ownerMint,
    nestedMint,
    classicToken,
    token2022,
    [memberA.PublicKey, memberB.PublicKey]);
```

`RecoverNestedWithSigners` is the same-program multisig convenience. An empty signer list makes the
wallet itself a signer; a nonempty list marks the wallet nonsigning and appends the provided signer
metas in order, with at most eleven supplied signers. Supply those signers when building the
transaction. Mixed-program and multisig forms also require a deployed ATA processor supporting
those layouts.

## Advanced Token-2022 interfaces

The pinned Token-2022 client contracts include extension allocation/initialization, transfer fees,
metadata, token groups, transfer hooks, confidential-transfer/fee/mint-burn instruction families,
native proof-program PODs, and the ElGamal registry. Group and member values have fixed typed decoders:

```csharp
Instruction growAccount = Token2022Program.Reallocate(
    tokenAccount,
    payer.PublicKey,
    owner.PublicKey,
    [Token2022ExtensionType.MemoTransfer, Token2022ExtensionType.CpiGuard]);

Instruction configureTransferFees = Token2022Program.InitializeTransferFeeConfig(
    mint,
    transferFeeAuthority.PublicKey,
    withdrawWithheldAuthority.PublicKey,
    basisPoints: 25,
    maximumFee: 1_000_000);

Instruction initializeMetadata = Token2022Program.InitializeTokenMetadata(
    metadata: mint,
    updateAuthority: metadataAuthority.PublicKey,
    mint: mint,
    mintAuthority: mintAuthority.PublicKey,
    name: "Example Token",
    symbol: "EX",
    uri: "https://example.invalid/token.json");

Instruction pointAtMetadata = Token2022Program.InitializeMetadataPointer(
    mint,
    authority: metadataAuthority.PublicKey,
    metadataAddress: mint);
```

Extension initializers for a new mint must be placed before the base `TokenProgram.InitializeMint`
instruction when required by that extension's processor. In particular, initialize the metadata pointer
before the mint, then initialize the variable-length token metadata after the base mint is initialized.
`Reallocate` is for extending an existing token account and requires its payer and owner signatures.

**Strict extension instruction decoding.** Decode the complete instruction bytes, including
both tags, to obtain typed fields for the fifteen extension families:

```csharp
TokenExtensionInstructionData decodedExtension = Token2022Program.DecodeExtensionInstructionData(
    configureTransferFees.Data)
    ?? throw new FormatException("Unsupported or noncanonical extension instruction.");
if (decodedExtension is TokenTransferFeeInstructionData decodedFee)
    Console.WriteLine($"{decodedFee.Name}: {decodedFee.TransferFeeBasisPoints} bps, cap={decodedFee.MaximumFee}");

var compatibleProjection = TokenProgram.DecodeInstructionData(configureTransferFees.Data);
Console.WriteLine(compatibleProjection?.ExtensionData?.Name);
```

The explicit decoder requires exact canonical lengths, recognized outer/inner tags, canonical booleans,
and valid state enum values; unsupported or malformed data returns null. The existing top-level decoder
keeps its compatibility behavior, with a nullable typed `ExtensionData` projection. Typed results cover
transfer fees, confidential transfer/fees/mint-burn, default state, memo/CPI toggles, interest, hooks and
pointers, scaled UI amounts, pausing, and permissioned burn. Ciphertexts, keys, and floating-point POD
fields are decoded without proof verification or runtime-validity guarantees.

```csharp
using SolSharp.Programs;

Instruction initializeGroup = Token2022Program.InitializeTokenGroup(
    groupAccount,
    groupMint,
    mintAuthority.PublicKey,
    updateAuthority: groupAuthority.PublicKey,
    maximumSize: 10_000);

byte[] groupBytes = (await rpc.GetAccountInfoAsync(groupAccount))!.Data;
TokenGroupState group = TokenGroupState.Decode(groupBytes)
    ?? throw new InvalidOperationException("Malformed token-group state");
Console.WriteLine($"{group.Size}/{group.MaximumSize}");
```

Transfer-hook extra accounts may be literal keys or PDAs derived from instruction/account data. The
resolver follows the SPL TLV/seed contract in order, de-escalates duplicate privileges, and appends the
hook program plus validation PDA to a Token-2022 transfer:

```csharp
using SolSharp.Core.Constants;
using SolSharp.Core.Primitives;
using SolSharp.Programs;

async ValueTask<ReadOnlyMemory<byte>?> FetchAccountData(PublicKey address, CancellationToken ct)
    => (await rpc.GetAccountInfoAsync(address, cancellationToken: ct))?.Data;

var token2022 = PublicKey.Parse(SolanaProgramIds.Token2022Program);
var transfer = TokenProgram.TransferChecked(
    source, mint, destination, owner.PublicKey, amount, decimals, token2022);

Instruction transferWithHookAccounts = await TransferHookProgram.AddExtraAccountsForExecuteAsync(
    transfer,
    hookProgramId,
    source,
    mint,
    destination,
    owner.PublicKey,
    amount,
    FetchAccountData);
```

Confidential builders intentionally accept exact caller-generated ciphertext/proof PODs through
`ConfidentialProofLocation` and `ElGamalProofProgram`. SolSharp validates widths, instruction offsets,
accounts, and discriminators, but does not claim to generate or verify zero-knowledge proofs locally;
use a compatible audited cryptographic provider for those bytes.

For example, a public-key-validity proof can be verified immediately before creating its registry. The
relative offset is measured from the registry instruction, so `-1` refers to the preceding verifier:

```csharp
Instruction verifyRegistryKey = ElGamalProofProgram.VerifyProof(
    ElGamalProofInstruction.VerifyPubkeyValidity,
    publicKeyValidityProofData);
Instruction createRegistry = ElGamalRegistryProgram.CreateRegistry(
    owner.PublicKey,
    ConfidentialProofLocation.AtInstructionOffset(-1));

Instruction[] registrySetup = [verifyRegistryKey, createRegistry];

var registryAddress = ElGamalRegistryProgram.GetRegistryAddress(owner.PublicKey);
byte[] registryBytes = (await rpc.GetAccountInfoAsync(registryAddress))!.Data;
ElGamalRegistryState registry = ElGamalRegistryProgram.DecodeState(registryBytes)
    ?? throw new InvalidOperationException("Malformed ElGamal registry state");
```

Ordinary confidential transfers and withdrawals use the same proof-location model. In this example every
proof has already been verified into a context-state account; use signed relative offsets instead when the
proof instructions are composed into the same transaction:

```csharp
Instruction confidentialTransfer = Token2022Program.TransferConfidentialTokens(
    source,
    mint,
    destination,
    newSourceDecryptableAvailableBalance,
    auditorCiphertextLow,
    auditorCiphertextHigh,
    owner.PublicKey,
    ConfidentialProofLocation.AtContextState(equalityContext),
    ConfidentialProofLocation.AtContextState(validityContext),
    ConfidentialProofLocation.AtContextState(rangeContext));

Instruction confidentialWithdraw = Token2022Program.WithdrawConfidentialTokens(
    source,
    mint,
    amount,
    decimals,
    newSourceDecryptableAvailableBalance,
    owner.PublicKey,
    ConfidentialProofLocation.AtContextState(equalityContext),
    ConfidentialProofLocation.AtContextState(rangeContext));
```

Permissioned confidential burns keep the mint's permissioned-burn authority distinct from the token
account owner. Proofs may be referenced by signed relative instruction offsets or by pre-verified context
accounts; any proof-verification instructions still have to be composed into the transaction separately:

```csharp
using SolSharp.Core.Primitives;
using SolSharp.Programs;

static Instruction BuildPermissionedConfidentialBurn(
    PublicKey tokenAccount,
    PublicKey mint,
    PublicKey permissionedBurnAuthority,
    PublicKey owner,
    ReadOnlySpan<byte> newDecryptableAvailableBalance,
    ReadOnlySpan<byte> auditorCiphertextLow,
    ReadOnlySpan<byte> auditorCiphertextHigh,
    PublicKey equalityContext,
    PublicKey validityContext,
    PublicKey rangeContext)
    => Token2022Program.BurnPermissionedConfidentialTokens(
        tokenAccount,
        mint,
        permissionedBurnAuthority,
        newDecryptableAvailableBalance,
        auditorCiphertextLow,
        auditorCiphertextHigh,
        owner,
        ConfidentialProofLocation.AtContextState(equalityContext),
        ConfidentialProofLocation.AtContextState(validityContext),
        ConfidentialProofLocation.AtContextState(rangeContext));
```

## Attaching a memo

```csharp
var tx = new TransactionBuilder()
    .SetRecentBlockhash(blockhash)
    .AddInstruction(SystemProgram.Transfer(payer.PublicKey, recipient, lamports))
    .AddInstruction(MemoProgram.Memo("gm", payer.PublicKey))  // signer(s) optional
    .Build(payer);
```

## Native programs and account state

The native client layer follows the pinned System, Stake, Vote, loader, Compute Budget, ALT, Memo, and
signature-precompile contracts. Composite helpers return instruction arrays without hiding the signers
that must be supplied to `TransactionBuilder`:

```csharp
Instruction[] payouts = SystemProgram.TransferMany(
    payer.PublicKey,
    (recipient, lamports),
    (feeCollector, feeLamports));

Instruction initializePrefunded = SystemProgram.CreateAccountAllowPrefund(
    prefundedAccount.PublicKey,
    space: accountDataLength,
    owner: targetProgramId);

Instruction[] createSeededNonce = SystemProgram.CreateNonceAccountWithSeed(
    payer.PublicKey,
    nonceAccount,
    nonceBase.PublicKey,
    seed: "durable-nonce",
    authority: nonceAuthority,
    lamports: nonceRent);

Instruction recoverNestedAta = AssociatedTokenAccount.RecoverNested(
    payer.PublicKey,
    ownerMint,
    nestedMint,
    tokenProgram: token2022);
```

`TransferMany` and seeded-nonce helpers return multiple ordinary instructions; add all of them to the
builder and supply every signer identified above. `RecoverNested` derives the three canonical ATA
addresses and emits the current one-byte instruction tag.

```csharp
using SolSharp.Programs;
using SolSharp.Wallet;

using var stakeAccount = Keypair.Generate();
var authorities = new StakeAuthorized(payer.PublicKey, payer.PublicKey);
var noLockup = new StakeLockup(UnixTimestamp: 0, Epoch: 0, Custodian: default);

Instruction[] createAndDelegate = StakeProgram.CreateAccountAndDelegateStake(
    payer.PublicKey,
    stakeAccount.PublicKey,
    voteAccount,
    authorities,
    noLockup,
    stakeLamports);

var tx = new TransactionBuilder()
    .SetRecentBlockhash(blockhash)
    .AddInstructions(createAndDelegate)
    .Build(payer, stakeAccount);
```

**Compact Stake account lists.** `StakeProgramCompact` implements stake-interface 5.1.1's
shorter lists. For a supporting deployed Stake processor, opt in explicitly:

```csharp
Instruction delegateCompact = StakeProgramCompact.DelegateStake(
    stakeAccount.PublicKey, payer.PublicKey, voteAccount);
Instruction[] createCompact = StakeProgramCompact.CreateAccountAndDelegateStake(
    payer.PublicKey,
    stakeAccount.PublicKey,
    voteAccount,
    authorities,
    noLockup,
    stakeLamports);
```

Use the delegate instruction for an already initialized stake account, or the create composite for a
new account, not both. The class also exposes compact initialize/checked initialize, seeded creation,
authorize/checked/seeded authorize, withdraw, deactivate, and merge forms. Add every instruction in a
returned composite and supply its required signers. `StakeProgram` retains the longer compatible
lists; compact construction does not discover processor support or change the 200-byte stake state.

Loader helpers likewise preserve every signer and wire step. This creates a Loader V4 account, writes one
ELF chunk, and constructs the deploy instruction; the caller still chooses funding, chunking, simulation,
and transaction boundaries:

```csharp
using var programAccount = Keypair.Generate();
Instruction[] createProgram = LoaderV4Program.CreateBuffer(
    payer.PublicKey,
    programAccount.PublicKey,
    programLamports,
    programAuthority.PublicKey,
    programLength: checked((uint)elfBytes.Length),
    recipient: payer.PublicKey);
Instruction writeProgram = LoaderV4Program.Write(
    programAccount.PublicKey,
    programAuthority.PublicKey,
    offset: 0,
    bytes: elfBytes);
Instruction deployProgram = LoaderV4Program.Deploy(
    programAccount.PublicKey,
    programAuthority.PublicKey);
```

`UpgradeableBpfLoaderProgram` exposes the corresponding buffer, deploy, upgrade, authority, extend, close,
and ProgramData-PDA operations for Loader V3.

**Canonical Loader V3 bytes.** Deploy and upgrade now follow loader-v3-interface 9.0.0,
which always drains the source buffer. The retained `closeBuffer` argument accepts only `true`;
passing `false` throws `ArgumentException`. Close emits the canonical close discriminator without a
tombstone byte; the retained `tombstone` argument accepts only `false`.

For an existing Program account and a populated buffer, construct the canonical upgrade:

```csharp
static Instruction BuildUpgrade(
    PublicKey program,
    PublicKey populatedBuffer,
    PublicKey upgradeAuthority,
    PublicKey spillRecipient)
    => UpgradeableBpfLoaderProgram.Upgrade(
        program, populatedBuffer, upgradeAuthority, spillRecipient);

static Instruction BuildBufferClose(PublicKey buffer, PublicKey recipient, PublicKey authority)
    => UpgradeableBpfLoaderProgram.CloseBuffer(buffer, recipient, authority);
```

`DeployWithMaximumProgramLength` and `DeployInstruction` use the same canonical deploy layout.
Do not rely on the old switch to preserve a buffer after deploy/upgrade; plan funding and buffer
lifetime around the deployed loader's behavior.

`FeatureGateProgram.ActivateWithLamports` and
`RevokePendingActivation` mirror the governance-facing feature interface; they do not grant authority to
activate arbitrary cluster features.

Account decoders reject wrong sizes, option tags, discriminators, alignment, and hostile collection
counts before allocation. For example:

```csharp
byte[] stakeBytes = (await rpc.GetAccountInfoAsync(stakeAccountAddress))!.Data;
StakeAccountState stake = StakeAccountState.Parse(stakeBytes);

byte[] loaderBytes = (await rpc.GetAccountInfoAsync(programDataAddress))!.Data;
UpgradeableBpfLoaderState loader = UpgradeableBpfLoaderState.Parse(loaderBytes);

byte[] voteBytes = (await rpc.GetAccountInfoAsync(voteAccount))!.Data;
VoteStateVersions voteState = VoteStateVersions.Parse(voteBytes);
Console.WriteLine($"{voteState.Version}: {voteState.Votes.Count} tower entries");
```

**Development Vote V5.** The 951-byte V5 interface uses discriminator 4 and replaces
the legacy tower/credit representation. It is decoded separately from `VoteStateVersions.Parse`,
which continues to return V1.14.11/V3/V4 states:

```csharp
if (VoteStateV5.IsCorrectSizeAndInitialized(voteBytes))
{
    VoteStateV5 v5 = VoteStateV5.Parse(voteBytes);
    Console.WriteLine($"node={v5.Node}, latest vote={v5.LatestVote}, root={v5.RootSlot}");
    Console.WriteLine($"pending delegator rewards={v5.PendingDelegatorRewards}, commission={v5.InflationRewardsCommissionBasisPoints} bps");
    foreach (var accumulated in v5.AccumulatedLamports)
        Console.WriteLine($"epoch={accumulated.Epoch}, lamports={accumulated.Lamports}");
}
```

Recognizing the allocation/discriminator is not full validation; `Parse` also bounds the active
accumulated-lamport entries. Reserved location/tail bytes and raw commission values are preserved.
The compressed BLS key is exposed without cryptographic validation. This is vote-interface 10.0.0
development compatibility, not a claim that stable Agave or a particular cluster stores V5.
`VoteProgram.DepositDelegatorRewards` includes the newer read-only System Program meta, but stable
Agave 4.5.0 rejects that instruction regardless of its account list. Legacy vote/tower instructions
also remain wire helpers whose runtime availability depends on the deployed Vote program.

Current sysvar IDs live in `Sysvars`; their bounded account decoders live in
`SolSharp.Core.SysvarStates`. Fetch and validate the account owner before parsing its exact layout:

```csharp
using SolSharp.Core.Constants;
using SolSharp.Core.Primitives;
using SolSharp.Core.SysvarStates;

var clockAccount = await rpc.GetAccountInfoAsync(PublicKey.Parse(Sysvars.Clock));
if (clockAccount is null || clockAccount.Owner != PublicKey.Parse(Sysvars.Owner))
    throw new InvalidOperationException("Clock sysvar is missing or has the wrong owner.");

ClockSysvarState clock = ClockSysvarState.Parse(clockAccount.Data);
Console.WriteLine($"slot {clock.Slot}, epoch {clock.Epoch}");
```

Clock, Rent, EpochSchedule, EpochRewards, LastRestartSlot, SlotHashes, SlotHistory, and StakeHistory
are decoded without unbounded collection allocations. `SlotHistorySysvarState.Check(slot)` returns
`Future`, `TooOld`, `Found`, or `NotFound` against the runtime's fixed 1,048,576-slot window.

**Local stake activation.** Fetch and parse StakeHistory, then evaluate an existing
delegation for an explicit epoch:

```csharp
var historyAccount = await rpc.GetAccountInfoAsync(PublicKey.Parse(Sysvars.StakeHistory))
    ?? throw new InvalidOperationException("StakeHistory sysvar is missing.");
if (historyAccount.Owner != PublicKey.Parse(Sysvars.Owner) || historyAccount.Executable)
    throw new InvalidOperationException("Invalid StakeHistory owner or executable state.");
var history = StakeHistorySysvarState.Parse(historyAccount.Data);
ulong? newRateActivationEpoch = null; // set to the target cluster's verified transition epoch when applicable

if (stake.Stake is { } delegated)
{
    StakeHistoryEntry activation = delegated.Delegation.GetActivationStatus(clock.Epoch, history, newRateActivationEpoch);
    Console.WriteLine($"effective={activation.Effective}, activating={activation.Activating}, deactivating={activation.Deactivating}");
}
```

`GetActivationStatus(epoch, history, newRateActivationEpoch)` follows stake-interface 5.1.1's
warmup/cooldown rules. Pass the target cluster's known epoch for the 25%-to-9% rate transition as the
third argument; null retains the earlier rate. The helper does not discover that activation epoch.
Use stake state, history, and epoch observations appropriate to the same cluster and evaluation point.

Precompile helpers can embed one verification payload or reference bytes in another instruction through
typed offset records. This builds the exact self-contained Ed25519 layout consumed by Agave:

```csharp
using SolSharp.Programs;
using SolSharp.Wallet;

using var signer = Keypair.Generate();
byte[] payload = "authorize session"u8.ToArray();
Signature signature = signer.SignSignature(payload);

Instruction verify = Ed25519Program.CreateInstruction(
    payload,
    signature.ToBytes(),
    signer.PublicKey.ToBytes());
```

Secp256k1 and Secp256r1 use the same account-free precompile model. The Rust-compatible Secp256k1
convenience helper writes transaction instruction index 0 into its offset record, so add the returned
instruction first in the transaction. For any other position, use `CreateOffsetsInstruction` with explicit
instruction indexes. Ed25519 and Secp256r1 self-contained helpers use the current-instruction sentinel and
do not have this position constraint. Supply signatures produced by the appropriate external curve
implementation; SolSharp constructs the exact verifier layouts:

```csharp
// This helper must be transaction instruction 0.
Instruction verifyEthereumSignature = Secp256k1Program.CreateInstruction(
    payload,
    compactSecp256k1Signature,
    recoveryId,
    ethereumAddress);
Instruction verifyPasskeySignature = Secp256r1Program.CreateInstruction(
    payload,
    compactLowSSecp256r1Signature,
    compressedSecp256r1PublicKey);
```

`InstructionsSysvar.Serialize`, `ReadInstruction`, and `ReadInstructionRelative` expose the native
instruction-introspection account layout off chain, which is useful for validating those cross-instruction
offsets before submitting a transaction.

## Versioned (v0) transactions and address lookup tables

A v0 transaction can load extra accounts from an on-chain Address Lookup Table (ALT) instead of listing
them all in the message. Fetch the table, wrap it, hand it to the builder, and call `BuildV0`.

```csharp
using SolSharp.Programs;

var tableKey = PublicKey.Parse("…");

// Fetch + decode the table (SolSharp.Rpc model), then wrap it for the builder.
var fetched = await rpc.GetAddressLookupTableAsync(tableKey)
    ?? throw new InvalidOperationException("lookup table not found");
if (fetched.IsUsable is not true)
    throw new InvalidOperationException("lookup table usability cannot be established without SlotHashes");
var table = new AddressLookupTableAccount(tableKey, fetched.Addresses);

var tx = new TransactionBuilder()
    .SetRecentBlockhash(blockhash)
    .SetAddressLookupTables(table)
    .AddInstruction(SystemProgram.Transfer(payer.PublicKey, recipient, lamports))
    .BuildV0(payer);

await rpc.SendTransactionAsync(tx.Serialize());
```

Accounts that appear in the table (and are not signers or program IDs) are drained out of the static keys
and referenced through the table, shrinking the transaction. Building and managing the table itself is done
with `AddressLookupTableProgram` (`CreateLookupTable`, `ExtendLookupTable`, `FreezeLookupTable` — permanently
locks the table immutable, `DeactivateLookupTable`, `CloseLookupTable`).

For canonical table creation, only the payer signs; the future table authority is a read-only non-signer,
matching the currently activated Solana runtime behavior.

`IsActive` means only that deactivation has not begun. A deactivating table remains usable during its
SlotHashes cooldown, so transaction code should inspect nullable `IsUsable`: `true` is known usable and
`null` means the RPC response lacks enough SlotHashes history to decide safely. `Addresses` is the
context-visible prefix and deliberately hides entries appended in the response slot; `StoredAddresses`
retains the full serialized list for inspection.

When the application has fetched the SlotHashes sysvar itself, the standalone Programs decoder exposes the
exact Rust SDK decision instead of the RPC model's conservative estimate: parse `AddressLookupTableState`,
then call `GetStatus`, `IsActive`, `GetActiveAddresses`, or `Lookup` with the current slot and a decoded
`SlotHashesSysvarState`. Same-slot extensions remain hidden and a table stays active throughout cooldown.

## SIMD-0385 V1 transactions

V1 is supported by the pinned Solana SDK and was
[activated on mainnet on September 15, 2026, at epoch 1035](https://solana.com/upgrades/larger-transaction-sizes).
It stores all account addresses
inline (there are no address lookup tables), carries compute and fee settings in the message itself, begins
with `0x81`, and places its fixed number of signatures **after** the message. Build it explicitly with
`SetV1Config` and `BuildV1`:

```csharp
using SolSharp.Programs;

var v1 = new TransactionBuilder()
    .SetRecentBlockhash(blockhash)
    .SetV1Config(new TransactionConfigV1
    {
        PriorityFee = 5_000,                    // total lamports, not micro-lamports per CU
        ComputeUnitLimit = 200_000,
        LoadedAccountsDataSizeLimit = 64 * 1024,
        HeapSize = 32 * 1024
    })
    .AddInstruction(SystemProgram.Transfer(payer.PublicKey, recipient, lamports))
    .BuildV1(payer);

byte[] wire = v1.Serialize();
Console.WriteLine(v1.Version); // V1
```

Do not submit an empty `TransactionConfigV1` by accident: its missing compute-unit and loaded-account-data
limits mean zero, so it is normally unusable at runtime; only the omitted heap size has a nonzero default
(32 KiB).

**Decoding and cluster admission are separate.** `MessageV1.MaxAccounts` now reflects the
single-byte wire count, 255, instead of the earlier 64-account admission ceiling. Recompile consumers
that used this inlined constant. The strict codec retains its 12-signature and 64-instruction limits,
valid heap settings, and unique account keys. `Validate`/serialize/deserialize can accept a message that
a target cluster will reject; they do not enforce the 4096-byte transaction-size ceiling.

Optional admission checks apply 64 accounts by default, 96 when the stable 96-account feature is active,
or 128 when both the 96-account and development 128-account features are active. The 4096-byte limit
includes every required 64-byte signature slot. Thus a wire-encodable count need not fit a submit-ready
transaction.

The pinned runtime controls V1 through the cluster feature `enable_tx_v1`
(`SolanaFeatureIds.EnableTransactionV1`). Mainnet activation does not establish support on a private or
older cluster; the feature account can be checked before sending there:

```csharp
using SolSharp.Core.Constants;
using SolSharp.Core.Primitives;
using SolSharp.Programs;

var featureKey = PublicKey.Parse(SolanaFeatureIds.EnableTransactionV1);
var featureOwner = PublicKey.Parse(SolanaProgramIds.FeatureProgram);
var featureAccount = await rpc.GetAccountInfoAsync(featureKey);

bool v1Enabled = featureAccount is not null
    && featureAccount.Owner == featureOwner
    && !featureAccount.Executable
    && FeatureAccountState.TryParse(featureAccount.Data, out var feature)
    && feature!.IsActive;
```

**Preflight for a known cluster.** Query the feature accounts on the target node and
supply the observations explicitly:

```csharp
async Task<bool> IsFeatureActiveAsync(string id)
{
    var account = await rpc.GetAccountInfoAsync(PublicKey.Parse(id), commitment: Commitment.Finalized);
    return account is not null
        && account.Owner == PublicKey.Parse(SolanaProgramIds.FeatureProgram)
        && !account.Executable
        && FeatureAccountState.TryParse(account.Data, out var state)
        && state!.IsActive;
}

if (!await IsFeatureActiveAsync(SolanaFeatureIds.EnableTransactionV1))
    throw new InvalidOperationException("V1 activation is not established on this cluster.");

var admission = new TransactionAdmissionOptionsV1
{
    AccountLockLimit96Active = await IsFeatureActiveAsync(SolanaFeatureIds.IncreaseTransactionV1AccountLockLimit96),
    AccountLockLimit128Active = await IsFeatureActiveAsync(SolanaFeatureIds.IncreaseTransactionV1AccountLockLimit128)
};
v1.ValidateV1ForSubmission(admission); // validates the signed message snapshot and required signature slots

var unsignedV1 = new TransactionBuilder()
    .SetFeePayer(payer.PublicKey)
    .SetRecentBlockhash(blockhash)
    .SetV1Config(new TransactionConfigV1
    {
        ComputeUnitLimit = 200_000,
        LoadedAccountsDataSizeLimit = 64 * 1024
    })
    .SetV1AdmissionOptions(admission)
    .AddInstruction(SystemProgram.Transfer(payer.PublicKey, recipient, lamports))
    .BuildMessageV1();
unsignedV1.ValidateForSubmission(admission);
```

The feature IDs are `txv1aq4pp281K9um3tnPgkfX8UqtFT6wcVW3hNezGLL` (V1),
`28mfE1G1NQXsPZCEFSUe2YdX35v3ZVSKvqZBKQfq7HFp` (96 accounts), and
`CqijsG1WUeeLRtFNE89UdY7Z1cnhJ4WLgrSS4knP4xSY` (development 128 accounts).
`SetV1AdmissionOptions` applies to `BuildMessageV1` and `BuildV1`, with rejection before signing.
Without it, builders enforce the codec rules only. `MessageV1.ValidateForSubmission` checks an
unsigned message; `Transaction.ValidateV1ForSubmission` checks the captured bytes used for serialization.
These local checks neither verify signatures, check blockhash lifetime, nor simulate execution.
Node configuration can override feature-selected limits, and other runtime rules still apply.

## Decoding a transaction

Parse a serialized transaction (from `getTransaction`, a log, or a wallet) back into a `Transaction`.

```csharp
using SolSharp.Programs;

byte[] raw = Convert.FromBase64String(base64Tx);
var tx = Transaction.Deserialize(raw);

Console.WriteLine(tx.Version); // Legacy, V0, or V1
Console.WriteLine($"required signers: {tx.Message.RequiredSignatures}");
foreach (var key in tx.Message.AccountKeys)
    Console.WriteLine(key);
```

Offline and multisig workflows use the required signer slots exposed by `RequiredSignerKeys` and `Signatures`.
`PartialSign` fills only matching slots and retains existing signatures; `AddSignature` verifies an externally
produced typed `Signature` against the exact message before inserting it. `SignAll` applies signers and fails if
any required slot remains absent. The older `Sign` name remains a compatibility alias for `PartialSign`.

```csharp
using SolSharp.Core.Primitives;
using SolSharp.Wallet;

byte[] signable = tx.GetMessageBytes();       // send these exact bytes to an external signer
Signature external = Signature.Parse(externalSignatureBase58);

tx.PartialSign(payer)
  .AddSignature(cosignerPublicKey, external); // cryptographically verified before insertion

if (!tx.IsFullySigned || !tx.VerifySignatures())
    throw new InvalidOperationException("transaction signatures are incomplete or invalid");

Hash messageHash = tx.VerifyAndHashMessage();
string resubmittable = tx.ToBase64();
```

`VerifySignaturesWithResults()` returns one boolean per required signer, which is useful for showing exactly
which participant is still missing or invalid. A deserialized transaction retains the exact message bytes its
existing signatures cover, so later mutation of the object graph cannot silently retarget those slots.

### Analyzing a historical transaction

`getTransaction` returns the decoded bytes plus rich metadata. Parse the bytes, **decompile** the instructions
(resolving each account index to a public key and signer/writable flags), read the token-balance deltas, and
decode any failure into a typed error:

```csharp
var fetched = await rpc.GetTransactionAsync(signature);
if (fetched is not null)
{
    var parsed = Transaction.Deserialize(fetched.Transaction);

    // Resolve instructions to program ids + account keys. A v0 transaction loads accounts from lookup tables:
    var instructions = parsed.Message is MessageV0 v0
        ? v0.DecompileInstructions(await FetchTablesAsync(rpc, v0))
        : parsed.Message.DecompileInstructions();

    foreach (var ix in instructions)
        Console.WriteLine($"{ix.ProgramId} over {ix.Accounts.Count} accounts");

    foreach (var post in fetched.Meta?.PostTokenBalances ?? [])
        Console.WriteLine($"{post.Mint}: {post.UiTokenAmount.UiAmountString}");

    var wireVersion = fetched.Version?.IsLegacy is true
        ? "legacy"
        : fetched.Version?.Number?.ToString() ?? "omitted";
    Console.WriteLine($"version={wireVersion} index={fetched.TransactionIndex} " +
                      $"compute={fetched.Meta?.ComputeUnitsConsumed} cost={fetched.Meta?.CostUnits}");
    if (fetched.Meta?.ReturnData is { } returned)
        Console.WriteLine($"{returned.ProgramId} returned {returned.Data.Length} bytes");

    if (fetched.Meta?.Error is { } error)   // typed failure reason
        Console.WriteLine(error.InstructionError?.CustomCode is { } code
            ? $"failed with program error {code}"
            : error.ToString());
}

// Fetch and wrap the lookup tables a v0 message references:
static async Task<IReadOnlyList<AddressLookupTableAccount>> FetchTablesAsync(SolanaRpcClient rpc, MessageV0 message)
{
    var tables = new List<AddressLookupTableAccount>();
    foreach (var lookup in message.AddressTableLookups)
    {
        var table = await rpc.GetAddressLookupTableAsync(lookup.AccountKey)
            ?? throw new InvalidOperationException($"lookup table {lookup.AccountKey} not found");
        tables.Add(new AddressLookupTableAccount(lookup.AccountKey, table.Addresses));
    }
    return tables;
}
```

`MessageV0.GetAccountKeys(tables)` gives the full resolved account list (static + lookup-loaded), so you can
map a balance entry's `accountIndex` back to a public key.

**Optional transaction metadata.** Raw and parsed transaction metadata now preserve
`LoadedAccountsDataSize` when the node supplies it. Older responses retain null:

```csharp
var transactionDetails = await rpc.GetTransactionAsync(signature);
var parsedDetails = await rpc.GetParsedTransactionAsync(signature);
Console.WriteLine($"loaded bytes: raw={transactionDetails?.Meta?.LoadedAccountsDataSize}, parsed={parsedDetails?.Meta?.LoadedAccountsDataSize}");
```

Default raw and parsed transaction reads, block reads, and block subscriptions advertise
`maxSupportedTransactionVersion: 1`, so they can read legacy, v0, and V1 transactions. The returned wire
bytes can be parsed locally:

```csharp
var fetchedTransaction = await rpc.GetTransactionAsync(
    signature,
    commitment: Commitment.Confirmed)
    ?? throw new InvalidOperationException("transaction not found");
var decodedTransaction = Transaction.Deserialize(fetchedTransaction.Transaction);
```

This changes the default version ceiling from v0 to V1. An application that only handles legacy/v0 can
retain the previous behavior with `GetTransactionWithMaxVersionAsync(signature, 0)`,
`GetParsedTransactionWithMaxVersionAsync(signature, 0)`, `GetParsedBlockWithMaxVersionAsync(slot, 0)`,
or the corresponding `Subscribe*BlocksWithMaxVersionAsync` methods. The full transaction/block options
also default `MaxSupportedTransactionVersion` to `1`; explicitly set it to `0` for a v0 ceiling or `null`
to omit the field and use the node's legacy-only default for transaction bodies. Base58 and binary
transaction encodings do not support V1 on newer nodes; use base64, JSON, or jsonParsed when accepting V1.
A parsed V1 message exposes its nullable settings through `tx.Message.TransactionConfig`. Read its
resource limits and total priority fee there, rather than scanning ComputeBudget instructions.

### Walking an address's history, or a whole block

To find the transactions in the first place, page through an address's signatures (newest first) or
fetch a block:

```csharp
// Page backwards through an address's history:
var page = await rpc.GetSignaturesForAddressAsync(account,
    new GetSignaturesForAddressOptions { Limit = 100 });
foreach (var entry in page)
    Console.WriteLine($"{entry.Signature} slot={entry.Slot} failed={entry.Err is not null}");

if (page.Count > 0)
{
    var older = await rpc.GetSignaturesForAddressAsync(account,
        new GetSignaturesForAddressOptions { Before = page[^1].Signature });
    Console.WriteLine($"older page: {older.Count} entries");
}

// A block's transaction signatures (feed each to GetTransactionAsync as needed):
var block = await rpc.GetBlockAsync(slot);          // null when the slot was skipped
if (block is not null)
{
    foreach (var blockSignature in block.Signatures)
        Console.WriteLine(blockSignature);
}

// Or every transaction in the block already decoded by the node (indexer-style):
var parsedBlock = await rpc.GetParsedBlockAsync(slot);
if (parsedBlock is not null)
{
    foreach (var entry in parsedBlock.Transactions)
        Console.WriteLine($"fee: {entry.Meta?.Fee}");
}

// Schema-changing upstream choices stay lossless as JSON instead of being projected into
// one misleading model. Here only signatures and block rewards are requested:
var configuredBlock = await rpc.GetBlockWithOptionsAsync(
    slot,
    new GetBlockOptions
    {
        Encoding = RpcTransactionEncoding.Base64,
        TransactionDetails = RpcTransactionDetails.Signatures,
        Rewards = true,
        Commitment = Commitment.Finalized,
        MaxSupportedTransactionVersion = 1
    });

// The same exact-encoding path is available for one transaction:
var configuredTransaction = await rpc.GetTransactionWithOptionsAsync(
    signature,
    new GetTransactionOptions
    {
        Encoding = RpcTransactionEncoding.Json,
        Commitment = Commitment.Confirmed,
        MinContextSlot = lastObservedSlot
    });

var statuses = await rpc.GetSignatureStatusesWithOptionsAsync(
    [signature],
    new GetSignatureStatusesOptions
    {
        SearchTransactionHistory = true,
        Commitment = Commitment.Finalized,
        MinContextSlot = lastObservedSlot
    });
foreach (var status in statuses)
    Console.WriteLine(status?.ConfirmationStatus ?? "not found");
```

`GetTransactionOptions.MinContextSlot` and the commitment/minimum-slot signature-status configuration
require a node implementing [Agave's transaction freshness extension](https://github.com/anza-xyz/agave/commit/f46e7976fd37d2fc5eea919d5b28bb5ff7fd17e9).
Older nodes may ignore these fields; confirm provider support before relying on a freshness guarantee.
The node checks its context slot at the requested commitment, not the transaction's historical slot.
An insufficient context returns `RpcException` with code `-32016` (`MinContextSlotNotReached`), rather
than an ordinary missing-transaction result. Omitted freshness fields preserve upstream defaults;
in particular, `GetSignatureStatusesAsync` and an unset status-options commitment still use `processed`.

## Reading parsed transactions

When you'd rather not Borsh-decode instructions yourself, ask the node to do it: the `jsonParsed` encoding
returns recognized instructions, token balances and logs already decoded. SolSharp exposes this as a separate
read path that sits alongside the raw one. The upstream response is a union: a recognized instruction carries
its typed `Parsed` action, while an unrecognized instruction carries raw `ProgramId` / `Accounts` / `Data`.
SolSharp preserves whichever branch the node returned without inventing fields absent from that branch.

```csharp
var tx = await rpc.GetParsedTransactionAsync(signature);
if (tx is not null)
{
    foreach (var ix in tx.Message.Instructions)
    {
        if (ix.Parsed is { } parsed)
            Console.WriteLine($"{ix.Program} {parsed.Type}");        // recognized: typed action + decoded fields
        else
            Console.WriteLine($"{ix.ProgramId} over {ix.Accounts?.Count ?? 0} accounts");  // unrecognized: raw
    }

    foreach (var balance in tx.Meta?.PostTokenBalances ?? [])         // token balances, already decoded
        Console.WriteLine($"{balance.Owner} holds {balance.UiTokenAmount.UiAmountString} of {balance.Mint}");

    foreach (var log in tx.Meta?.LogMessages ?? [])
        Console.WriteLine(log);
}
```

`Parsed.Info` is a `JsonElement`, so you read whatever fields the specific instruction type carries:

```csharp
var parsedTx = await rpc.GetParsedTransactionAsync(signature)
    ?? throw new InvalidOperationException("transaction not found");
var transfer = parsedTx.Message.Instructions.First(ix => ix.Parsed?.Type == "transfer");
ulong lamports = transfer.Parsed!.Info.GetProperty("lamports").GetUInt64();
```

`GetParsedBlockAsync(slot)` returns a whole block of parsed transactions and enriches each entry with its
`Slot`, `BlockTime`, and ledger-order `TransactionIndex`. `SubscribeParsedBlocksAsync` streams the node's
parsed block payload together with `ParsedBlockNotification.Slot`; transaction-level `Slot`, `BlockTime`,
and `TransactionIndex` remain `null` in that streaming shape because PubSub does not place them on each
transaction. As with the raw path, `GetParsedTransactionAsync` returns `null` when the signature isn't found
and `GetParsedBlockAsync` returns `null` for a skipped slot.

The same `jsonParsed` encoding decodes **account** state too: `GetParsedAccountInfoAsync` returns the node's
typed view of a recognized account (an SPL token account or mint, a stake account, …) and falls back to raw
bytes when the owning program is unknown. `SubscribeParsedAccountAsync` streams that same parsed view over the
WebSocket.

```csharp
var account = await rpc.GetParsedAccountInfoAsync(usdcMint);
if (account?.Parsed is { } parsed)
    Console.WriteLine($"{account.Program} {parsed.Type}");                  // recognized, e.g. "spl-token" "mint"
else if (account is not null)
    Console.WriteLine($"{account.Owner}: {account.RawData?.Length ?? 0} raw bytes"); // unrecognized program
```

## Cluster and validator info

Beyond accounts and transactions, the client reads the cluster's own state:

```csharp
var epoch = await rpc.GetEpochInfoAsync();                  // current epoch + slot progress
var votes = await rpc.GetVoteAccountsAsync();               // active + delinquent validators
var schedule = await rpc.GetLeaderScheduleAsync();          // leader slots by validator (current epoch)
var nodes = await rpc.GetClusterNodesAsync();               // gossip / TPU / RPC addresses + versions
var blocks = await rpc.GetBlocksAsync(startSlot, endSlot);  // confirmed slots in a range

foreach (var node in nodes)
    Console.WriteLine($"{node.ClientId} {node.TpuQuic} {node.Pubsub}");

// Staking rewards paid to a set of addresses for a given epoch (null per address when there were none):
var rewards = await rpc.GetInflationRewardAsync([voteAccount], epoch: 600);

// Full variants expose every effective pinned config field without changing convenient defaults:
var context = new RpcContextOptions
{
    Commitment = Commitment.Confirmed,
    MinContextSlot = lastObservedSlot
};
var latest = await rpc.GetLatestBlockhashWithOptionsAsync(context);
var oneValidator = await rpc.GetVoteAccountsWithOptionsAsync(
    new GetVoteAccountsOptions
    {
        VotePublicKey = voteAccount,
        KeepUnstakedDelinquents = true,
        DelinquentSlotDistance = 128
    });
var oneLeader = await rpc.GetLeaderScheduleWithOptionsAsync(
    new GetLeaderScheduleOptions { Identity = validator });
var fullSupply = await rpc.GetSupplyWithOptionsAsync(
    new GetSupplyOptions { ExcludeNonCirculatingAccountsList = false });
var sortedLargest = await rpc.GetLargestAccountsWithOptionsAsync(
    new GetLargestAccountsOptions
    {
        Filter = LargestAccountsFilter.Circulating,
        SortResults = true
    });
var contextualRewards = await rpc.GetInflationRewardWithOptionsAsync(
    [voteAccount],
    new GetInflationRewardOptions { Epoch = 600, MinContextSlot = lastObservedSlot });
```

**Vote-account leader keys and VAT ranks.** A supporting node can key its leader schedule
by vote account while still filtering the request by validator identity:

```csharp
var voteKeyedSchedule = await rpc.GetLeaderScheduleWithOptionsAsync(
    new GetLeaderScheduleOptions
    {
        Slot = slot,
        Identity = validator,
        KeyByVoteAccount = true,
        Commitment = Commitment.Finalized
    });
if (voteKeyedSchedule is not null)
    foreach (var (voteAddress, leaderSlots) in voteKeyedSchedule)
        Console.WriteLine($"{voteAddress}: {leaderSlots.Count} leader slots");

var rankResponse = await rpc.GetVatActiveSetRankMapAsync(
    slot,
    new GetVatActiveSetRankMapOptions
    {
        Identity = validator,
        MinContextSlot = lastObservedSlot
    });
if (rankResponse.Value is { } rankMap)
{
    Console.WriteLine($"finalized context={rankResponse.Context.Slot}, epoch={rankMap.Epoch}, total stake={rankMap.TotalStake}");
    foreach (var entry in rankMap.Validators)
        Console.WriteLine($"rank={entry.Rank}, node={entry.NodePublicKey}, vote={entry.VotePublicKey}, stake={entry.Stake}, BLS={entry.BlsPublicKeyCompressed}");
}
else
{
    Console.WriteLine("Epoch stakes are unavailable.");
}
```

`KeyByVoteAccount = null` preserves the old node default of identity keys. VAT queries use the epoch
containing `slot` and always evaluate finalized state; there is no selectable VAT commitment. The
context-wrapped value is null when epoch stakes are unavailable, while a non-null map with an empty
validator list means no identity matched. `TotalStake` always describes the unfiltered map. Compressed
BLS strings have validated encoding/length, not cryptographic validation. A minimum context slot above
the node's finalized bank returns an RPC error.

**Split reward reporting.** `InflationReward.Amount` remains the combined reward.
`BlockRewardAmount` preserves the optional block-revenue component, including an explicit zero:

```csharp
var epochRewards = await rpc.GetInflationRewardAsync([voteAccount], epoch: 600);
foreach (var reward in epochRewards)
{
    if (reward is null)
        continue;
    Console.WriteLine($"total={reward.Amount}, block revenue={reward.BlockRewardAmount?.ToString() ?? "not reported"}");
    if (reward.BlockRewardAmount is { } blockRevenue && blockRevenue <= reward.Amount)
        Console.WriteLine($"inflation component={reward.Amount - blockRevenue}");
}
```

An omitted or null component means unknown, not zero; availability also depends on activation before
the rewarded epoch. Typed `Reward` objects accept `BlockRevenueSharing` and `VATDebit` alongside the
older names, preserving signed lamport debits. Stable nodes normally record bank rewards at block
level rather than in each transaction's `Meta.Rewards`. The typed block shortcuts request no rewards;
request the full block JSON when bank rewards are needed:

```csharp
using System.Text.Json;

var rewardBlock = await rpc.GetBlockWithOptionsAsync(
    slot,
    new GetBlockOptions
    {
        TransactionDetails = RpcTransactionDetails.Signatures,
        Rewards = true,
        Commitment = Commitment.Finalized
    });
if (rewardBlock is { } body
    && body.TryGetProperty("rewards", out var bankRewards)
    && bankRewards.ValueKind == JsonValueKind.Array)
{
    foreach (var reward in bankRewards.EnumerateArray())
        Console.WriteLine($"{reward.GetProperty("rewardType")}: {reward.GetProperty("lamports")}");
}
```

Epoch structure, inflation, and network identity:

```csharp
var epochSchedule = await rpc.GetEpochScheduleAsync();      // slots per epoch, warmup, offsets
var governor = await rpc.GetInflationGovernorAsync();       // inflation parameters
var rate = await rpc.GetInflationRateAsync();               // current total/validator/foundation split
var genesis = await rpc.GetGenesisHashAsync();              // identifies the network (mainnet/devnet/...)
var agGenesis = await rpc.GetAgGenesisCertificateAsync();   // null until Alpenglow consensus is active
var identity = await rpc.GetIdentityAsync();                // the queried node's identity key
var leader = await rpc.GetSlotLeaderAsync();                // current slot leader
var minStake = await rpc.GetStakeMinimumDelegationAsync();  // minimum stake delegation, lamports
```

Block timing, production, and history bounds:

```csharp
var time = await rpc.GetBlockTimeAsync(slot);               // Unix seconds, null when unavailable
var limited = await rpc.GetBlocksWithLimitAsync(slot, 10);  // up to N confirmed slots from a start
var commitment = await rpc.GetBlockCommitmentAsync(slot);   // stake voted per confirmation depth

// Leader slots vs. blocks actually produced, per validator (current epoch by default):
var production = await rpc.GetBlockProductionAsync(identity: validator, firstSlot: 100, lastSlot: 200);
foreach (var (validatorIdentity, counts) in production.ByIdentity)
    Console.WriteLine($"{validatorIdentity}: {counts.BlocksProduced}/{counts.LeaderSlots}");

var first = await rpc.GetFirstAvailableBlockAsync();        // oldest block the node still has
var minLedger = await rpc.GetMinimumLedgerSlotAsync();      // lowest slot in the node's ledger
var snapshot = await rpc.GetHighestSnapshotSlotAsync();     // full + incremental snapshot slots
```

Node throughput and the largest wallets:

```csharp
// TPS material: transactions and slots per sampled window, newest first (max 720 samples):
var samples = await rpc.GetRecentPerformanceSamplesAsync(limit: 60);
var tps = samples.Average(s => (double)s.NumTransactions / s.SamplePeriodSecs);

// The 20 largest accounts by balance, optionally one side of the circulating-supply split:
var largest = await rpc.GetLargestAccountsAsync(filter: LargestAccountsFilter.Circulating);

var retransmit = await rpc.GetMaxRetransmitSlotAsync();     // highest slot from retransmitted shreds
var inserted = await rpc.GetMaxShredInsertSlotAsync();      // highest slot inserted into the ledger
```

And the basics — node health and version, chain progress, SOL supply, upcoming leaders, and
blockhash liveness:

```csharp
var healthy = await rpc.GetHealthAsync();                   // false when the node is behind
var version = await rpc.GetVersionAsync();                  // solana-core version + feature set
var height = await rpc.GetBlockHeightAsync();               // blocks below the current slot
var txCount = await rpc.GetTransactionCountAsync();         // transactions processed by the cluster
var solSupply = await rpc.GetSupplyAsync();                 // total / circulating / non-circulating
var leaders = await rpc.GetSlotLeadersAsync(slot, 10);      // the next 10 slot leaders from a slot
var alive = await rpc.IsBlockhashValidAsync(blockhash);     // can this blockhash still anchor a tx?
```

## WebSocket subscriptions

All subscriptions share one connection and survive dropped connections (auto-reconnect + resubscribe).
Slots, roots, slot updates, and votes arrive as `IAsyncEnumerable`; account, program, logs, signature,
and block subscriptions return a `ChannelReader`.

The consumer loops below are independent examples: select the streams you need and consume them
concurrently in a service. A long-running slot loop will not fall through into the next example.

```csharp
using SolSharp.Core.Constants;
using SolSharp.Core.Primitives;
using SolSharp.Rpc;
using SolSharp.Rpc.Models;
using SolSharp.Rpc.Streaming;

await using var ws = new SolanaWsClient();
await ws.ConnectAsync(new Uri("wss://api.mainnet-beta.solana.com"));
var tokenProgram = PublicKey.Parse(SolanaProgramIds.TokenProgram);

// Slots:
await foreach (var slot in ws.SubscribeSlotsAsync())
    Console.WriteLine(slot.Slot);

// Logs mentioning a program (ChannelReader):
var logs = await ws.SubscribeLogsAsync(tokenProgram);
await foreach (var note in logs.ReadAllAsync())
    Console.WriteLine(note.Value!.Signature);

// Select all logs using the filter supported by newer nodes:
var allLogs = await ws.SubscribeLogsWithFilterAsync(LogsSubscriptionFilter.All);

// Account changes:
var accounts = await ws.SubscribeAccountAsync(tokenProgram);
await foreach (var note in accounts.ReadAllAsync())
    Console.WriteLine(note.Value!.Lamports);

// Preserve the node's exact account-data branch while selecting an effective PubSub encoding:
var exactAccounts = await ws.SubscribeAccountWithOptionsAsync(
    tokenProgram,
    new AccountSubscriptionOptions
    {
        Encoding = RpcAccountEncoding.JsonParsed,
        Commitment = Commitment.Confirmed
    });
await foreach (var note in exactAccounts.ReadAllAsync())
{
    var data = note.Value!.Data;
    if (data is RpcAccountData.Parsed parsed)
        Console.WriteLine($"{parsed.Program}: {parsed.Value}");
    else if (data is RpcAccountData.Encoded fallback)
        Console.WriteLine($"fallback: {fallback.Encoding}");
}

// programSubscribe also applies the account-filter union:
var ownerBytes = PublicKey.Parse(SolanaProgramIds.SystemProgram).ToBytes();
var programAccounts = await ws.SubscribeProgramWithOptionsAsync(
    tokenProgram,
    new ProgramSubscriptionOptions
    {
        Encoding = RpcAccountEncoding.Base64Zstd,
        Commitment = Commitment.Confirmed,
        Filters =
        [
            AccountFilter.DataSize(165),
            AccountFilter.DataSizeUnsigned(165UL), // accepts the full upstream u64 range
            AccountFilter.MemoryCompareRaw(32, ownerBytes),
            AccountFilter.TokenAccountState()
        ]
    });

// Ask for the optional early "receivedSignature" event, then the final processed result:
var signatureEvents = await ws.SubscribeSignatureWithOptionsAsync(
    transactionSignature,
    new SignatureSubscriptionOptions { EnableReceivedNotification = true });
await foreach (var note in signatureEvents.ReadAllAsync())
    Console.WriteLine(note.Value!.Kind);

// A schema-changing block configuration is deliberately returned as raw JSON:
var rawBlocks = await ws.SubscribeBlocksWithOptionsAsync(
    BlockSubscriptionFilter.Mentions(someProgram),
    new BlockSubscriptionOptions
    {
        Encoding = RpcTransactionEncoding.Base64,
        TransactionDetails = RpcTransactionDetails.Signatures,
        ShowRewards = true,
        MaxSupportedTransactionVersion = 1
    });
```

Also available: `SubscribeRootsAsync` (rooted slots, like `SubscribeSlotsAsync`), `SubscribeProgramAsync`
(with base58/base64/raw memcmp, unsigned data-size, and token-account-state filters),
`SubscribeSignatureAsync`, `SubscribeBlocksAsync`, and the `jsonParsed`
streams `SubscribeParsedBlocksAsync` / `SubscribeParsedAccountAsync` / `SubscribeParsedProgramAsync`.
Block subscriptions accept V1 by default. Use `SubscribeParsedBlocksWithMaxVersionAsync(0)` for a legacy/v0
consumer, or set `BlockSubscriptionOptions.MaxSupportedTransactionVersion` explicitly to `0` or `null`.
For parsed V1 notifications, the execution settings are in each transaction's `Message.TransactionConfig`.
Cancel any channel subscription by
cancelling the `CancellationToken` you pass in. A returned `ChannelReader` supports multiple concurrent
consumers; each notification is delivered to one reader.

`RpcAccountEncoding.Binary` yields `RpcAccountData.LegacyBinary` (the bare legacy base58 string).
`Base58`, `Base64`, and `Base64Zstd` yield a tagged `RpcAccountData.Encoded`; `JsonParsed` yields
`RpcAccountData.Parsed` for a program the node recognizes and a base64 `Encoded` fallback otherwise.
Account subscriptions apply encoding and commitment, and program subscriptions also apply filters.

**WebSocket data slices.** Agave 4.5.0 applies `DataSlice` to binary account and program
notifications. For example, subscribe to an account's first eight bytes:

```csharp
var slicedChanges = await ws.SubscribeAccountWithOptionsAsync(
    account,
    new AccountSubscriptionOptions
    {
        Encoding = RpcAccountEncoding.Base64,
        Commitment = Commitment.Confirmed,
        DataSlice = new DataSlice(0, 8)
    });
await foreach (var note in slicedChanges.ReadAllAsync())
    Console.WriteLine(note.Value!.Data);
```

The program equivalent sets `ProgramSubscriptionOptions.DataSlice`; its filters continue to evaluate
the complete account. For example, add `DataSlice = new DataSlice(0, 32)` to the `programAccounts`
configuration above. Null requests all data; a zero length or an offset beyond the account returns
empty binary data. Parsed token records use another encoder and are not sliced; a binary fallback
can still be sliced. Older nodes may ignore `dataSlice`, so verify provider behavior before relying on
it for bandwidth reduction. Slice parameters participate in subscription identity and reconnect replay.
Account/program `minContextSlot` and program `withContext`/`sortResults` remain unexposed no-op PubSub
fields; use the corresponding HTTP options when those controls are required.

Slot updates and the historical gossip-vote stream are marked *unstable* by Solana, so their
availability and wire shapes depend on the node version:

```csharp
// Every stage a slot moves through: firstShredReceived, createdBank, frozen (with
// transaction stats), optimisticConfirmation, root, dead. Richer than SubscribeSlotsAsync:
await foreach (var update in ws.SubscribeSlotsUpdatesAsync())
    Console.WriteLine($"{update.Slot} {update.Type} fails={update.Stats?.NumFailedTransactions}");

// Historical gossip-vote stream: only use with an older node known to emit these notifications.
// Older nodes require --rpc-pubsub-enable-vote-subscription:
await foreach (var vote in ws.SubscribeVotesAsync())
    Console.WriteLine($"{vote.VotePubkey} voted on {vote.Slots[^1]}");
```

Agave 4.5.0 can accept `voteSubscribe` and return an ID without ever emitting vote notifications;
the audited Agave 5.0 development snapshot removes the method. An accepted subscription is not proof
of a live vote feed. Likewise, `LogsSubscriptionFilter.AllWithVotes` includes simple votes on older
nodes, aliases `All` in 4.5.0, and is removed by the development successor. Prefer `All` for those
newer nodes. Choosing that filter does not restore the historical vote stream.

When a server returns the same ID for `All` and `AllWithVotes` at the same
commitment, SolSharp delivers notifications to both readers. Each reader can be cancelled separately.
Servers that return distinct IDs retain their distinct feeds. Unrelated duplicate IDs remain errors.

The reconnect policy is tunable through `SolanaWsClientOptions`: `AutoReconnect` (on by default), the
`ReconnectInitialDelay` → `ReconnectMaxDelay` exponential backoff, and `MaxReconnectAttempts` (`0` retries
forever). When reconnect attempts are exhausted — or auto-reconnect is off — every subscription completes
with the connection error. `SubscriptionAckTimeout` (30 seconds by default)
covers the send queue, the write and the acknowledgement for each subscription, including replay.
Each physical send has a finite deadline as well. A stalled write ends the connection so that
the reconnect policy can take effect. Cancelling one caller does not cancel a shared write.
`MaxPendingSubscriptionRequests` (1,024 by default) caps the combined number of live ACK waits
and compact late-ACK cleanup records. After a timeout or cancellation, the subscription, sink, and request
parameters are released while a generation-scoped cleanup record remains so a late successful ACK can still
be unsubscribed; once the cap is reached, further subscriptions fail before they are sent until an ACK or
connection drop frees space. The same setting separately caps pending unsubscribe cleanup.
The receive loop can deliver unrelated notifications during cleanup. If cleanup exceeds its bound
or an outbound send stalls, the client ends the connection and applies the reconnect policy.

`ReceiveTimeout` (off by default) treats a connection with no complete message for the given interval as
dropped, so auto-reconnect can replace a silently half-open socket. Only data messages surfaced to the
receive loop reset the timer; protocol ping/pong frames do not. Enable it only when subscribed traffic is guaranteed
to be frequent (slot subscriptions, busy programs): on a legitimately quiet subscription, such as an
account that rarely changes, it would force a reconnect cycle — and a notification gap — every interval.

Incoming data is bounded in both directions. `MaxMessageSizeBytes` (64 MiB by default) rejects an oversized
WebSocket message; the connection then closes and, with auto-reconnect on, is re-established — raise the
limit if you stream heavy parsed blocks. `SubscriptionBufferCapacity` (1,024 by default) limits unread
notifications per subscription: a consumer that falls behind is faulted and unsubscribed rather than
consuming memory without bound, so raise it for bursty feeds like `programSubscribe` on a busy program.
The item limit is reinforced by encoded-size budgets: `MaxBufferedNotificationBytesPerSubscription`
(64 MiB by default) and `MaxBufferedNotificationBytesTotal` (256 MiB by default). Each unread notification
is charged by the UTF-8 size of its full JSON-RPC WebSocket message. A subscription that would exceed either
byte budget is faulted and unsubscribed. Reading an item releases its charge; writer completion and reconnect
do not release unread items because completed channel readers can still drain their buffered data. Stopping an
`IAsyncEnumerable` early discards its private unread backlog and releases that budget immediately.
Other subscriptions and the shared connection continue running. A subscribe the node rejects throws
`InvalidOperationException` carrying the node error code and message; a notification that fails to decode
also faults only its own subscription. Disposing the client completes every channel and stream.

## Confirming a transaction

Two ways to wait for a signature to reach a commitment level — poll, or get pushed over the WebSocket.

```csharp
// Poll getSignatureStatuses until confirmed:
var status = await rpc.ConfirmTransactionAsync(signature);
Console.WriteLine(status.ConfirmationStatus);

// Or wait for a single push over the WebSocket (no polling):
var result = await ws.ConfirmSignatureAsync(signature);
if (result.IsError)
    Console.WriteLine("transaction failed on-chain");
```

`SendAndConfirmTransactionAsync` wraps the send-then-poll flow and throws `TransactionFailedException` if the
transaction lands but errors.

Both HTTP send-and-confirm methods validate the confirmation commitment and
timeout before sending bytes. A pre-cancelled call sends nothing. A zero confirmation timeout
is valid and can expire after submission. A timeout or cancellation after a send does not prove
that the transaction failed. Check the original signature before considering another transfer.
Each signature-status response must contain exactly one entry per requested signature.
An unknown signature has a null entry. Missing or extra entries throw `System.Text.Json.JsonException`.

Both confirmation paths accept any non-negative timeout (or `Timeout.InfiniteTimeSpan`); long WebSocket
timeouts are chunked internally instead of hitting the platform timer limit.

**Confirmation until blockhash expiry.** Retain the blockhash and its last valid height
from the same response, and use the same commitment for fetching, preflight, height checks, and
confirmation:

```csharp
var commitment = Commitment.Confirmed;
var lifetime = await rpc.GetLatestBlockhashAsync(commitment);
var expiringTransaction = new TransactionBuilder()
    .SetRecentBlockhash(lifetime.Blockhash)
    .AddInstruction(SystemProgram.Transfer(payer.PublicKey, recipient, lamports))
    .Build(payer);

try
{
    string confirmedSignature = await rpc.SendAndConfirmTransactionUntilExpiredAsync(
        expiringTransaction.Serialize(),
        lifetime.LastValidBlockHeight,
        commitment: commitment,
        timeout: TimeSpan.FromMinutes(2));
    Console.WriteLine(confirmedSignature);
}
catch (TransactionExpiredException ex)
{
    Console.WriteLine($"{ex.Signature} was not observed landed before height {ex.LastValidBlockHeight} expired.");
}
```

If the transaction was already sent, call `ConfirmTransactionUntilExpiredAsync(signature,
lifetime.LastValidBlockHeight, commitment)` instead. That method returns `SignatureStatus` even for
an on-chain failure, so inspect `IsError`/`Err`; the send-and-confirm wrapper throws
`TransactionFailedException` for failed execution at the requested commitment.

Ordinary polls stay in the recent status cache, including after a lower-commitment status appears.
If the recent status is missing and `getBlockHeight` exceeds the last valid height, the helper
queries transaction history. Only a valid null entry in that final lookup establishes observed
expiry. A node without transaction history can still confirm a recent transaction. If a final
lookup is required but unavailable, its RPC error (such as `-32011`) propagates and the outcome
remains unknown. A visible status can still reach higher commitment after the height limit.
The confirmation timeout raises
`TimeoutException`, caller cancellation remains `OperationCanceledException`, and RPC/transport
failures retain their normal exceptions. `TransactionExpiredException` reports this node's
observation, not proof about every fork.

Default send options set preflight to the selected commitment; explicit options must match it.
The wrapper sends once and never rebuilds, signs, or resubmits; node forwarding retries still follow
`SendTransactionOptions.MaxRetries`. Use a new lifetime only when rebuilding and resigning deliberately.
These helpers are for recent-blockhash transactions, not durable nonces, whose validity follows nonce
account state. The original timeout-only confirmation methods remain available.

## Durable nonces

A blockhash expires after roughly a minute; a durable nonce lets a transaction be signed now and submitted
later. Create the nonce account once, then anchor transactions to its current nonce value.

```csharp
using SolSharp.Programs;

// One-time setup: create + initialize the nonce account (80 bytes, rent-exempt).
using var nonceKeypair = Keypair.Generate();
var rent = await rpc.GetMinimumBalanceForRentExemptionAsync(SystemProgram.NonceAccountLength);
var setup = new TransactionBuilder()
    .SetRecentBlockhash((await rpc.GetLatestBlockhashAsync()).Blockhash)
    .AddInstructions(SystemProgram.CreateNonceAccount(payer.PublicKey, nonceKeypair.PublicKey, payer.PublicKey, rent))
    .Build(payer, nonceKeypair);
await rpc.SendAndConfirmTransactionAsync(setup.Serialize());

// Later — sign a transaction that stays valid until the nonce is advanced:
var nonce = await rpc.GetNonceAccountAsync(nonceKeypair.PublicKey)
    ?? throw new InvalidOperationException("nonce account not found");

var tx = new TransactionBuilder()
    .SetDurableNonce(nonceKeypair.PublicKey, payer.PublicKey, nonce.Nonce) // prepends AdvanceNonceAccount
    .AddInstruction(SystemProgram.Transfer(payer.PublicKey, recipient, lamports))
    .Build(payer);

await rpc.SendTransactionAsync(tx.Serialize());
```

`SetDurableNonce` uses the nonce value as the recent blockhash and prepends the required
`AdvanceNonceAccount` instruction, so each submission consumes the nonce exactly once. The two anchoring
modes are mutually exclusive: calling `SetRecentBlockhash` afterward switches the builder back to blockhash
anchoring and drops the pending `AdvanceNonceAccount`, just as `SetDurableNonce` replaces a previously set
blockhash. A nonce-advance-only transaction is valid too; no additional instruction is required.

`CreateNonceAccount` above is a convenience pair — `CreateAccount` + `InitializeNonceAccount`, also
available separately. `CreateNonceAccountWithSeed` returns the corresponding seeded create+initialize
pair when the nonce address was derived with `ProgramDerivedAddress.CreateWithSeed`. The rest of the nonce
lifecycle is one instruction each:
`SystemProgram.WithdrawNonceAccount(nonceAccount, authority, recipient, lamports)` moves lamports out of
the account, and `SystemProgram.AuthorizeNonceAccount(nonceAccount, authority, newAuthority)` hands it to
a new authority. To migrate a legacy nonce-state account, add
`SystemProgram.UpgradeNonceAccount(nonceAccount)` to a transaction; the nonce account is writable but no
authority signature is required by that instruction.

## Program-derived addresses (PDAs)

```csharp
using System.Text;
using SolSharp.Programs;
using SolSharp.Wallet;   // IsOnCurve

var (pda, bump) = ProgramDerivedAddress.FindProgramAddress(
    [Encoding.UTF8.GetBytes("vault"), owner.ToBytes()],
    programId);

// Check whether a key is a valid Ed25519 point (PDAs are off-curve):
bool onCurve = somePublicKey.IsOnCurve();

// The create_program_address counterpart: derive from explicit seeds (bump included, no search).
// Returns false when the result lands on the curve:
if (ProgramDerivedAddress.TryCreateProgramAddress([seed, bumpSeed], programId, out var address))
    Console.WriteLine(address);

// System create_with_seed derivation is SHA-256(base || UTF-8 seed || owner).
// Unlike a PDA, its result is allowed to be on the Ed25519 curve.
var seededAddress = ProgramDerivedAddress.CreateWithSeed(baseAddress, "vault", ownerProgram);
```

A derivation accepts at most `MaxSeeds` (16) seeds — the bump counts toward the limit — of up to
`MaxSeedLength` (32) bytes each, matching the runtime's rules. `CreateWithSeed` takes one UTF-8 seed of
at most 32 encoded bytes and enforces the System Program's reserved-owner suffix rule.

## Batching RPC calls

`CreateBatch` queues several calls and submits them as one JSON-RPC batch — one HTTP round-trip instead of
N. Await the queued tasks only **after** starting `ExecuteAsync`; a per-call node error faults only that
call's task.

```csharp
var batch = rpc.CreateBatch();
var balance = batch.GetBalanceAsync(wallet.PublicKey);
var blockhash = batch.GetLatestBlockhashAsync();
var slot = batch.GetSlotAsync();

await batch.ExecuteAsync();   // one round-trip

Console.WriteLine($"{await balance} lamports at slot {await slot}");
```

Sends batch too — submit several signed transactions at once with `batch.SendTransactionAsync(bytes)`.
Note that some RPC providers disable or cap JSON-RPC batching; a non-batch reply surfaces as an
`RpcException`.

## Allocation-free serialization

For a signed or deserialized transaction, `Serialize()` allocates one right-sized output array.
To reuse a buffer, pair `GetSerializedLength()` with `TrySerialize(Span<byte>, out int)`.
The transaction reuses the captured message bytes. Unsigned messages can still allocate
temporary storage during validation.

```csharp
using SolSharp.Programs;

// Allocate once and reuse. Legacy/v0 admission is capped at 1232 bytes; SIMD-0385 V1 admits up to 4096.
var reusableBuffer = new byte[MessageV1.MaxTransactionSize];
Span<byte> buffer = reusableBuffer;

if (!tx.TrySerialize(buffer, out var written))
    throw new InvalidOperationException("buffer too small");

ReadOnlySpan<byte> wire = buffer[..written]; // hand to your transport without an intermediate array
```

`TrySerialize` writes nothing and returns `false` when the span is smaller than `GetSerializedLength()`
bytes. (`SolanaRpcClient.SendTransactionAsync` takes a `byte[]`, so with the typed client plain
`Serialize()` is the natural fit; the span path pays off with custom transports and pooled buffers.)

The same pattern exists one level down: `Message`, `MessageV0`, and `MessageV1` (via `ITransactionMessage`) expose
`GetSerializedLength()` and a span-writing `Serialize(Span<byte>)` overload for working with raw message
bytes before signing.

## Rate limits, custom endpoints, and headers

`AddSolanaRpc` takes an options delegate and an optional resilience delegate; the returned builder is a
standard `IHttpClientBuilder`, so you can add headers or swap the handler.

```csharp
using Microsoft.Extensions.DependencyInjection;
using SolSharp.Rpc;

services.AddSolanaRpc(
        options =>
        {
            options.Endpoint = "https://your-node.example/<token>";
            // Default: 128 MiB. Raise only when a provider returns larger legitimate block/account payloads.
            options.MaximumResponseContentLength = 256 * 1024 * 1024;
        },
        resilience =>
        {
            resilience.Retry.MaxRetryAttempts = 5;          // back off harder on a busy provider
            resilience.AttemptTimeout.Timeout = TimeSpan.FromSeconds(15);
            resilience.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(60);
        })
    .ConfigureHttpClient(http =>
        http.DefaultRequestHeaders.Add("x-api-key", apiKey)); // auth header for the provider
```

Transient reads and replay-safe signed transaction submissions use that retry policy. `RequestAirdropAsync`
is explicitly excluded: if a node executes an airdrop but its response is lost, automatically repeating the
request would create a second airdrop.

For single and batch calls the earliest finite deadline from `HttpClient.Timeout`
and the configured total resilience timeout covers sending and reading the response body.
The per-attempt limit controls the resilience pipeline. A timeout during body reading does
not cause a new request. An explicit caller cancellation retains its cancellation token.
When reading a stalled body, deadline expiry is reported as an `OperationCanceledException`
with an inner `TimeoutException`. Failures before response headers can also come from the
resilience pipeline. The HTTP deadline is separate from the confirmation polling timeout.

The response limit applies to both single and batch calls and is enforced while the HTTP body is streamed,
before the complete JSON document is buffered.

## Error handling

- **`RpcException`** — the node returned a JSON-RPC error; `Code` and `Message` carry the summary, while
  `ErrorData` preserves optional structured diagnostics such as preflight logs and units consumed.
- **`TransactionFailedException`** — both send-and-confirm methods throw this when the transaction
  reaches the requested commitment with an on-chain error. Inspect `Signature` and the error payload.
- **`TransactionExpiredException`** — from the expiry-aware helpers when the last valid
  block height is exceeded and no status is found in the final history lookup. This is separate from
  an on-chain failure, timeout, or cancellation.
- **`HttpRequestException`** — a transport-level failure or non-success status (after the resilience pipeline
  has exhausted its retries).
- **`FormatException`** — malformed input to a parser (`PublicKey.Parse`, `Keypair.Parse`, `Transaction.Deserialize`).

```csharp
try
{
    var signature = await rpc.SendAndConfirmTransactionAsync(tx.Serialize());
}
catch (TransactionFailedException ex)
{
    Console.WriteLine($"{ex.Signature} failed on-chain");
}
catch (RpcException ex)
{
    Console.WriteLine($"node rejected the request: {ex.Code} {ex.Message}");
    if (ex.ErrorData is { } data)
        Console.WriteLine(data.GetRawText());
}
```

## Publishing with Native AOT

SolSharp is Native AOT compatible out of the box — all JSON is source-generated (no reflection),
and every assembly is trimmable and builds clean under the trim/AOT analyzers. No extra configuration
is needed for managed functionality; enable AOT in your project:

```xml
<PropertyGroup>
  <PublishAot>true</PublishAot>
</PropertyGroup>
```

```bash
dotnet publish -c Release -r linux-x64
```

The result is a self-contained native binary with instant startup and no JIT — well suited to
bots and short-lived CLI tools. A complete working example lives in
[`samples/SolSharp.AotSmoke`](../samples/SolSharp.AotSmoke), which CI publishes natively and runs
on every push and pull request targeting `main`.

Two things to know when your own code meets AOT:

- **Your own JSON models need their own source generation.** `SolanaJsonSerializer.Options` covers
  the SolSharp wire primitives only. If you serialize your own types, declare a
  `JsonSerializerContext` for them; the SolSharp wire primitives (`PublicKey`, `Hash`, `Commitment`) keep their
  wire format under any options because their mappings live in `[JsonConverter]` attributes — and
  the public `CoreJsonContext` can be chained into your resolver if you register models that
  contain them.
- **Everything else is just C#.** Transaction building, signing, Borsh decoding, and the RPC/WS
  clients use no reflection, so no `rd.xml`, no trimmer hints, and no `DynamicDependency`
  annotations are required. BLS12-381 operations are the one native-backend exception: the dependency
  ships AOT-compatible assets for `linux-x64`, `linux-arm64`, `osx-x64`, `osx-arm64`, and `win-x64`.
