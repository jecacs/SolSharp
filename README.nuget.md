# SolSharp

[![Security checks](https://github.com/jecacs/SolSharp/actions/workflows/security.yml/badge.svg?branch=main)](https://github.com/jecacs/SolSharp/actions/workflows/security.yml?query=branch%3Amain)
[![CodeQL](https://github.com/jecacs/SolSharp/actions/workflows/codeql.yml/badge.svg?branch=main)](https://github.com/jecacs/SolSharp/actions/workflows/codeql.yml?query=branch%3Amain)
[![Unit test coverage](https://img.shields.io/badge/unit_test_coverage-93.7%25_line-brightgreen)](https://github.com/jecacs/SolSharp/blob/v5.0.0/README.md#quality-gates)
[![OpenSSF Scorecard](https://api.scorecard.dev/projects/github.com/jecacs/SolSharp/badge)](https://scorecard.dev/viewer/?uri=github.com/jecacs/SolSharp)

A modern, contract-driven, Native AOT-ready .NET SDK for Solana — keys and signatures,
program instructions, transaction wire formats, RPC, and WebSocket streaming. SolSharp is
independently implemented in C# from pinned Anza Solana SDK, Agave, and SPL source contracts.
No reflection is used by the library: JSON is source-generated, all four functional assemblies declare
Native AOT compatibility, and CI native-publishes and runs a consumer of the packed package.

SolSharp is built for low latency with focused dependencies and a dependency-light Core. If you are writing
bots, indexers, or backend services that talk to Solana from .NET and care about speed
and control, this is aimed at you.

## Why upgrade from 4.x?

We recommend upgrading from 4.x to 5.0.0, especially for indexers reading V1 transactions, wallets
using mnemonic recovery, and applications relying on RPC confirmation. Follow the
[4.x migration guide](https://github.com/jecacs/SolSharp/blob/v5.0.0/docs/USAGE.md#upgrading-from-4x)
when updating.

- **Indexers:** decode V1 messages with more than 64 inline addresses, up to the codec's 255-address
  limit. Explicit local submission checks separately enforce the target cluster's account and byte limits.
- **Wallets:** non-ASCII mnemonic imports fail clearly when runtime Unicode normalization is unavailable.
  Explicit raw UTF-8 recovery APIs support historical invariant-mode wallets; verify the recovered address.
- **RPC applications:** HTTP deadlines cover response-body reads, confirmation validates arguments and
  status response counts, and reward models preserve block-revenue splits and VAT reward kinds.
  Recent-blockhash confirmation distinguishes expiration from timeout or an on-chain error.

The release also adds typed Token-2022 extension state and calculations, binary WebSocket slices,
compact Stake instructions and an optimized ATA interface. Review the migration guide before
rebuilding or signing: the V1 address-count constant and canonical loader instruction bytes changed,
and the loader options `closeBuffer: false` and `tombstone: true` now throw.

**Upgrading from 3.x:** HTTP transaction/block reads and WebSocket block subscriptions now advertise
V1 support, and full options default `MaxSupportedTransactionVersion` to `1`. Existing base58/binary
configurations need an explicit `0` or `null`; use base64, JSON, or jsonParsed to accept V1. The
[4.0 migration guide](https://github.com/jecacs/SolSharp/blob/v5.0.0/docs/USAGE.md#upgrading-from-3x)
shows how to retain the previous behavior.

## Why SolSharp

- **Native AOT ready.** Source-generated JSON (no reflection), trimmable, AOT-clean — ship a
  self-contained native binary with instant startup. CI runs a native-compiled smoke test on every push
  and pull request targeting `main`.
- **Typed RPC clients.** HTTP JSON-RPC covers reads, submission, simulation, airdrops,
  batching, and multiplexed WebSocket subscriptions with automatic reconnect. Explicit account/program
  subscription options preserve the effective legacy binary, base58, base64, `jsonParsed` fallback, and
  `base64+zstd` response union. Server version and configuration determine which calls and notifications are available.
- **Wire-level control.** Spec-accurate legacy, v0, and feature-gated SIMD-0385 V1 transaction building,
  signing, and decoding —
  money-critical encodings are checked against exact vectors from pinned Rust contracts, not only
  against C# round trips.
- **Complete signing workflows.** Typed Ed25519 and BLS12-381 values, local/external/null signers,
  partial signing, Rust-compatible key import/export, vote-account-bound BLS proofs of possession,
  PoP-gated same-message BLS aggregation,
  and domain-separated Solana off-chain messages.
- **Traceable parity.** Exact upstream commit pins, coverage boundaries, and exclusions are published
  in the [Rust parity matrix](https://github.com/jecacs/SolSharp/blob/v5.0.0/docs/RUST_PARITY.md); SolSharp
  is independently written and is not an official Anza/Solana product.
- **Purposeful dependencies.** A dependency-light Core, allocation-free hot paths and span-based APIs;
  the RPC resilience pipeline and vetted Ed25519/BLS backends are included deliberately.
- **Measured quality.** Across the four functional assemblies, the reproducible .NET 10 Linux
  unit-coverage baseline covers 93.7% of hand-written production lines. CI merges overlapping reports,
  excludes generated sources, publishes line and branch details, enforces a 90% repository-wide line
  floor, and rejects documentation that overstates the current result.
- **Automated security gates.** Pull requests run direct/transitive NuGet auditing, dependency review,
  and CodeQL's extended C# queries; scheduled scans rerun the audit and CodeQL and report OpenSSF
  supply-chain posture. Ordinary CI/release restores are locked to committed dependency graphs, 5,000
  deterministic property-based hostile-input cases exercise transaction decoding per CI run, and the
  release workflow attaches the verified package, SHA-256 digest, and Sigstore/SLSA build provenance.

## Compared with Solnet and the official Rust contracts

Solnet is an established, ecosystem-oriented .NET SDK. The SolSharp 5.0.0 column uses the
[official Rust parity matrix](https://github.com/jecacs/SolSharp/blob/v5.0.0/docs/RUST_PARITY.md),
including the [Agave 4.5.0 HTTP server](https://github.com/anza-xyz/agave/blob/889c59a6add6f8f9ee10aa604d8efd93cd788353/rpc/src/rpc.rs)
and [PubSub server](https://github.com/anza-xyz/agave/blob/889c59a6add6f8f9ee10aa604d8efd93cd788353/rpc/src/rpc_pubsub.rs).
Solnet figures retain the historical audit of its
[published 8.7.0 release](https://github.com/bmresearch/Solnet/commit/e8df87bdb2006376ba3eea9e1d3b857c84fc5685)
and [source snapshot `ebec9e1`](https://github.com/bmresearch/Solnet/commit/ebec9e1a3b708dbe86d103dd8fcf869d0cd923b6).
They do not describe newer Solnet versions. The historical **50/53** RPC count uses the older
[53-method Agave client enum](https://github.com/anza-xyz/agave/blob/ab6553293094e59dee7d3e7c928c7fa1023d0684/rpc-client-types/src/request.rs#L12-L75);
it has not been recounted against the 54-method Agave 4.5.0 server.

| Capability | Official Rust SDK / Agave | SolSharp 5.0.0 | Solnet audited packages/source snapshots |
| --- | --- | --- | --- |
| **Transactions** | Legacy, V0, feature-gated SIMD-0385 V1 | Legacy/V0/V1 exact wire build, parse, signing, validation, and decompilation | Legacy/V0; the published decoder rejects versions above 0 |
| **HTTP RPC** | 54 HTTP method names on Agave 4.5.0 | 54/54 names, including `getVatActiveSetRankMap`, typed options/results, bounded reads, batching, confirmation and V1 reads by default | Historical 50/53 against the older client-enum baseline at the audited source snapshot |
| **PubSub** | Nine subscribe names on Agave 4.5.0; excludes unsubscribe names | 9/9 names, including the legacy vote API, binary slices, parsed account/program forms, early signature events and V1 block reads | Six families at the audited source snapshot: account, program, logs, signature, slot and root |
| **Programs** | Canonical native and SPL crates | Deep native/SPL coverage, extensive Token-2022 interfaces, typed state/instruction decoders | Broader ecosystem program set; the audited source snapshot adds an initial Token-2022 surface beyond the published package |
| **Offline signing** | Fixed slots, signer/presigner/null-signer, partial signing and verification | Typed fixed slots, partial/all signing, verified external signatures, `Presigner` / `NullSigner` | Partial signing and externally supplied signatures |
| **Deployment** | Native Rust crates | One package, generated JSON metadata, declared AOT compatibility, native-publish CI | Five modular packages; no published solution-wide AOT/trimming contract |
| **Provenance** | Authoritative source | Immutable base and scoped contract revisions, plus byte-level KATs | No immutable upstream revision matrix in audited documentation |

Counts describe API names, not runtime availability. Agave 4.5.0 can accept `voteSubscribe` without
ever emitting votes and aliases `allWithVotes` to `all`; the pinned development successor removes both
and six deprecated HTTP scans. See
[node and program availability](https://github.com/jecacs/SolSharp/blob/v5.0.0/docs/RUST_PARITY.md#node-and-program-availability).

The full comparison, including the exact revisions and counting scope,
is in the [repository README](https://github.com/jecacs/SolSharp/blob/v5.0.0/README.md#how-it-compares-to-solnet).

## Quick start

SolSharp 5.0.0 targets `net10.0` and follows .NET 10 servicing updates. A migration to .NET 11 is
not currently planned. Install the single package:

```bash
dotnet add package SolSharp --version 5.0.0
```

```csharp
using SolSharp.Rpc;
using SolSharp.Wallet;
using SolSharp.Programs;

// DI with a built-in resilience pipeline (or: new SolanaRpcClient(httpClient))
services.AddSolanaRpc("https://your-rpc-endpoint");

var lamports = await rpc.GetBalanceAsync(account);

// Build, sign, and send a transfer
using var payer = Keypair.Parse(secret);
var blockhash = (await rpc.GetLatestBlockhashAsync()).Blockhash;

var tx = new TransactionBuilder()
    .SetRecentBlockhash(blockhash)
    .AddInstruction(SystemProgram.Transfer(payer.PublicKey, recipient, 1_000_000))
    .Build(payer);

var signature = await rpc.SendAndConfirmTransactionAsync(tx.Serialize());
```

```csharp
// WebSocket streaming
using SolSharp.Rpc;
using SolSharp.Rpc.Streaming;

await using var ws = new SolanaWsClient();
await ws.ConnectAsync(new Uri("wss://your-rpc-endpoint"));
await foreach (var slot in ws.SubscribeSlotsAsync())
    Console.WriteLine(slot.Slot);

var accountChanges = await ws.SubscribeAccountWithOptionsAsync(
    account,
    new AccountSubscriptionOptions { Encoding = RpcAccountEncoding.JsonParsed });
```

## Learn more

- [Usage guide](https://github.com/jecacs/SolSharp/blob/v5.0.0/docs/USAGE.md) — a task-oriented
  cookbook: keys, export, mnemonics, signed off-chain messages, reads, SPL token state, priority fees, v0 + address lookup
  tables, SIMD-0385 V1, durable nonces, decoding transactions, subscriptions, batching, and confirmation.
- [GitHub repository](https://github.com/jecacs/SolSharp)
- [5.0.0 release and package provenance](https://github.com/jecacs/SolSharp/releases/tag/v5.0.0)
- [Changelog](https://github.com/jecacs/SolSharp/blob/v5.0.0/CHANGELOG.md)
- [Upstream parity and provenance](https://github.com/jecacs/SolSharp/blob/v5.0.0/docs/RUST_PARITY.md)
- [Third-party notices](https://github.com/jecacs/SolSharp/blob/v5.0.0/THIRD_PARTY_NOTICES.md)

## Security

SolSharp handles private keys and builds transactions that move funds. It has **not** been audited —
use at your own risk. Never export a raw private key to an RPC provider, hosted service, or third-party
transaction builder: keep signing behind `ISigner`, inspect and simulate, then send only signed bytes.

A green security badge means the automated checks found no known issue at the tested revision. It is not
a guarantee that the package is vulnerability-free and does not replace an independent security audit.

BLS operations use the packaged native `blst` backend on `linux-x64`, `linux-arm64`, `osx-x64`,
`osx-arm64`, and `win-x64`. Other RIDs can use the rest of SolSharp, but cannot call its BLS API.

To report a vulnerability, use the
[security policy](https://github.com/jecacs/SolSharp/blob/v5.0.0/SECURITY.md) — private reporting,
not a public issue.
