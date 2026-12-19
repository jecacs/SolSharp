# Rust SDK parity

SolSharp 5.0.0 is an independently implemented C# client SDK. Its wire contracts are derived
from and verified against pinned Anza Solana SDK, Agave, and Solana Program Library
sources. The pins below make every compatibility statement reproducible; parity is not
inferred from documentation pages or from another .NET SDK.

This matrix covers functionality that belongs in an application-side SDK: keys and
signatures, address derivation, messages and transactions, instruction construction,
account decoding, JSON-RPC, and PubSub. Validator runtime, banking, consensus, gossip,
TPU, ledger storage, node administration, and command-line tools are deliberately out of
scope.

## Base upstream contracts

| Repository | Commit | Contract used by SolSharp |
| --- | --- | --- |
| [anza-xyz/solana-sdk](https://github.com/anza-xyz/solana-sdk) | `ec7a0467e268774b724d55120ad952b518f27d64` | addresses, hashes, signatures, messages, transactions, native program interfaces |
| [anza-xyz/agave](https://github.com/anza-xyz/agave) | `ab6553293094e59dee7d3e7c928c7fa1023d0684` | JSON-RPC/PubSub schemas, runtime sanitization, transaction-version feature gates |
| [solana-program/token](https://github.com/solana-program/token) | `dbd89438108fda6ac40866d1ccfbb85f2e7436d4` | classic SPL Token instructions and account layouts |
| [solana-program/token-2022](https://github.com/solana-program/token-2022) | `6d87d47d6bbde19a02521164edd72d246c5736a7` | Token-2022 base instructions, extensions, and interface crate pins |
| [solana-program/associated-token-account](https://github.com/solana-program/associated-token-account) | `5ef2d950ccdebb35a73c77e8008910cf15a87a5f` | associated-token-account instructions and derivation |
| [solana-program/address-lookup-table](https://github.com/solana-program/address-lookup-table) | `8ebd5f4964454bc6b86d86ff191702d33c52490b` | address lookup table instructions and state |
| [solana-program/system](https://github.com/solana-program/system) | `8c47b48e8e129ab195db3e3d2a8334dd8bbd94aa` | System Program instructions and generated client layouts |

All repositories above are Apache-2.0 licensed. SolSharp remains MIT licensed; attribution
and the exact source pins shipped with the package are recorded in
`THIRD_PARTY_NOTICES.md`.

The transaction freshness extension is additionally checked against Agave commit
[`f46e7976fd37d2fc5eea919d5b28bb5ff7fd17e9`](https://github.com/anza-xyz/agave/commit/f46e7976fd37d2fc5eea919d5b28bb5ff7fd17e9):
`getTransaction.minContextSlot` and `getSignatureStatuses.commitment/minContextSlot`. These optional
fields require a node implementing that extension. The latter retains the upstream `processed`
commitment default when omitted; a context below the requested minimum returns RPC error `-32016`.
Older nodes may ignore the new configuration fields, so their presence in a request alone does not
establish a freshness guarantee.

## Additional upstream contracts

The following revisions extend or replace only the listed contracts in SolSharp 5.0.0.
The original revisions remain the historical published 4.0.2 baseline and the reference for unchanged
matrix entries. See [Upgrading from 4.x](USAGE.md#upgrading-from-4x) for migration requirements and
[the usage guide](USAGE.md) for examples. A development-source contract in this release does not
establish support on a stable node or activation on a cluster.

| Source | Additional revision | Contracts used in SolSharp 5.0.0 |
| --- | --- | --- |
| [Agave 4.5.0](https://github.com/anza-xyz/agave/tree/889c59a6add6f8f9ee10aa604d8efd93cd788353) | `889c59a6add6f8f9ee10aa604d8efd93cd788353` | HTTP methods and configuration, reward fields, binary subscription slices, V1 admission, loader and vote behavior |
| [Agave development snapshot](https://github.com/anza-xyz/agave/tree/a2d903634284021235b00e57da3e26633c6046ad) | `a2d903634284021235b00e57da3e26633c6046ad` | Optional transaction metadata size, dependent 128-account feature and endpoint migration notes |
| [Solana Message 6.0.0](https://github.com/anza-xyz/solana-sdk/tree/3904641b3dbc94221bf7dc84042bb9acf2b0280a/message) | `3904641b3dbc94221bf7dc84042bb9acf2b0280a` | V1 inline address count and serialized fixtures |
| [Loader v3 interface 9.0.0](https://github.com/anza-xyz/solana-sdk/tree/a7cccb30f118d7fc0f1a943e1e8560252d474ef6/loader-v3-interface) | `a7cccb30f118d7fc0f1a943e1e8560252d474ef6` | Canonical deploy, upgrade and close instructions |
| [Reward info 9.0.0](https://github.com/anza-xyz/solana-sdk/tree/5939a3bb9c1f4c0b07cac35a7c70d67e15eccbda/reward-info) | `5939a3bb9c1f4c0b07cac35a7c70d67e15eccbda` | VAT debit and block revenue sharing reward types |
| [Vote interface 7.3.0](https://github.com/anza-xyz/solana-sdk/tree/46a8f2ff9f5b9940d3e84fe69808d834d494f87b/vote-interface) | `46a8f2ff9f5b9940d3e84fe69808d834d494f87b` | DepositDelegatorRewards account list |
| [Vote interface 10.0.0](https://github.com/anza-xyz/solana-sdk/tree/4a612f00088eea48be8c24510cbf781a4159f5b0/vote-interface) | `4a612f00088eea48be8c24510cbf781a4159f5b0` | Standalone VoteStateV5 layout |
| [Stake interface 5.1.1](https://github.com/solana-program/stake/tree/bed72d02b1f68e7c5b317ad7117353f2243e9a48/interface) | `bed72d02b1f68e7c5b317ad7117353f2243e9a48` | Compact instruction account lists and integer stake activation calculation |
| [Associated Token Account](https://github.com/solana-program/associated-token-account/tree/efac70a21530802adc55b61259469d8c309b5d09) | `efac70a21530802adc55b61259469d8c309b5d09` | Optimized creation and extended nested recovery |
| [Token-2022](https://github.com/solana-program/token-2022/tree/23050008d15d60009e59f751df398b20ee801fa8) | `23050008d15d60009e59f751df398b20ee801fa8` | Extension state, instructions, sizing, fees and UI conversions |
| [Solana SDK](https://github.com/anza-xyz/solana-sdk/tree/c64de3982894f2f52d21ce84d89b7eae54fb2424/seed-phrase) | `c64de3982894f2f52d21ce84d89b7eae54fb2424` | Historical raw UTF-8 recovery and normalized mnemonic derivation |

HTTP transaction/block reads and WebSocket block subscriptions advertise a maximum transaction version
of `1` by default. Numeric overrides set a ceiling. Explicit `null` in the full options omits the field.
V1 admission depends on the target cluster.

## Status legend

- **Compatible** — the current public API covers the applicable pinned client contract and
  exact upstream vectors or equivalent cross-implementation vectors test its wire form.
- **Implemented** — the contract is present, but one or more explicitly named compatibility or
  packaged-runtime validation gates remain.
- **Partial** — useful support exists, but named client-side contracts remain missing.
- **In progress** — implementation is part of the current parity release.
- **Out of scope** — server/runtime behavior that a client SDK must not reimplement.

## Client parity matrix

The table describes the base contracts unless a row identifies an additional revision.
The [availability notes](#node-and-program-availability) qualify the supported combinations.

| Domain | Status | SolSharp coverage | Remaining work for the parity release |
| --- | --- | --- | --- |
| Address/PublicKey | Compatible | 32-byte value semantics, base58, JSON, byte copying, curve check | None in the pinned client contract |
| Hash | Compatible | 32-byte typed hash, base58/JSON, typed blockhash overloads | None in the pinned client contract |
| Ed25519 keypair/signature | Interoperable; verifier divergence documented | generation; Rust/wallet byte, base58, and `id.json` import/export; Bouncy Castle signing and verification with an additional small-order-`R` rejection; typed 64-byte signatures; honest-signature and RFC/upstream vectors | `PublicKey.Verify` is not a consensus-acceptance predicate for adversarial point encodings: it differs from pinned `verify_dalek` on 154/914 pathological C2SP CCTV vectors (63 accepted only by SolSharp, 91 accepted only by dalek; ordinary signatures are unaffected). A dalek-exact managed prototype was intentionally not shipped because validation showed severe CPU and allocation amplification suitable for denial-of-service abuse. |
| BLS12-381 keypair/signature | Implemented | Pinned min-pk proof-of-possession scheme, typed compressed values, vote-account derivation/signing/PoP vectors, strict subgroup/infinity validation, PoP-gated same-message aggregation | Packaged runtime execution is proven on Linux x64; execute the same package smoke on the other four advertised native RIDs |
| Signed off-chain messages | Wire-compatible; stricter parser | version-0 domain, restricted/limited/extended UTF-8 formats, bounded parse, hash, sign, verify, exact upstream vectors | Safe-direction difference: `Deserialize` validates the 16 signing-domain bytes, while the pinned decoder checks length and version but does not inspect that domain |
| BIP-39 and SLIP-0010 | Compatible | NFKD by default, explicit legacy raw UTF-8 recovery, and hardened wallet derivation paths | None in the pinned client contract |
| PDA and seeded addresses | Compatible | create/find program address, `create_with_seed`, canonical seed limits | None in the pinned client contract |
| Core encodings | Compatible | base58, canonical compact-u16, bounded Borsh primitives/collections/strings | Extend only when a public account/instruction contract requires another type |
| Sysvars and feature gates | Compatible | all current sysvar IDs; bounded Clock, Rent, EpochSchedule, EpochRewards, LastRestartSlot, SlotHashes, SlotHistory, StakeHistory and Instructions data; Feature activate/revoke clients | None in the pinned client contract |
| Legacy message | Compatible | compile, sanitize, serialize/deserialize, decompile | None |
| Message v0 + ALT | Compatible | compile, lookup extraction, sanitize, serialize/deserialize, decompile; context-slot address visibility and conservative deactivation usability | None |
| SIMD-0385 message v1 | Compatible | inline configuration, compile/sanitize/serialize/deserialize/decompile, original and Message 6.0.0 address-count vectors with optional admission checks | Runtime activation remains cluster-specific |
| Transaction envelope | Wire-compatible; stricter parser | version-routed legacy/v0/V1 serialization, typed signature slots, partial/full/external signing, per-slot verification, message hash, bounded allocation | Safe-direction difference: `Deserialize` rejects trailing bytes that pinned `wincode::deserialize` ignores |
| System Program | Compatible | full current application-side instruction set, including nonce upgrade, seeded nonce creation, prefunded creation, and transfer-many composition | None in the pinned client contract |
| Compute Budget | Compatible | unit limit/price, heap frame, loaded-account-data limit | None |
| Address Lookup Table Program | Compatible | create, extend, freeze, deactivate, close; strict account decoding; SlotHashes-aware status, active-address prefix, and indexed lookup | None |
| Memo Program | Compatible | strict UTF-8 memo construction with signer metas | None |
| Stake and Vote | Compatible | legacy and compact Stake account lists, activation status, historical tower and V2/BLS forms, bounded Stake and versioned Vote state plus standalone V5 | None in the pinned client contract |
| Native loaders, feature gate, and precompiles | Runtime-compatible | legacy, upgradeable (v3 interface 9.0.0) and V4 loader clients and raw runtime states; feature activation/revocation; Ed25519/Secp256k1/Secp256r1 self-contained and offset-table clients | Declared decoder difference: upgradeable-loader `None` authorities retain the runtime's fixed Buffer/ProgramData payload offsets 37/45 rather than the compact bincode/`jsonParsed` client offsets 5/13 |
| Classic SPL Token | Compatible | complete pinned instruction family, checked and multisig variants, fixed account/mint decoding | None in the pinned client contract |
| Associated Token Account | Compatible | create, idempotent create, recover nested, canonical derivation, optimized creation and extended recovery | None in the pinned client contract |
| Token-2022 base and non-confidential extensions | Compatible | base instructions, transfer fees, pointer/default-state/memo/CPI/interest/scaled/pausable/permissioned-burn extensions | None in the pinned client contract |
| Token metadata interface | Compatible | initialize, field update/removal, authority update, ranged emit | None in the pinned client contract |
| Token group and transfer-hook client helpers | Compatible | group/member instructions and state; validation PDA; extra-account-meta/seed codecs; bounded TLV decoding; async off-chain account resolution and de-escalation | None in the pinned client contract |
| Confidential Token-2022 client contracts | Compatible | confidential transfer/fee/mint-burn and permissioned confidential-burn instructions, raw POD proof locations, native proof-program and ElGamal-registry clients/state | ZK proof generation and ciphertext arithmetic are explicit cryptographic exclusions |
| Token/Token-2022 account decoding | Compatible | canonical base Mint/TokenAccount/multisig state, typed Token-2022 TLV/extensions, metadata/group/hook/registry state, and instruction decoders | None in the pinned client contract |
| HTTP JSON-RPC | Compatible | All 54 HTTP method names on the Agave 4.5.0 server; exact account-data encoding union and effective context/filter/slice/detail config variants; bounded responses, batching, typed errors, V1 raw/parsed reads by default, explicit version overrides, parsed V1 configuration, freshness options, compiled simulation CPI, vote-key schedules, rank maps, reward splits and block-height confirmation | None in the pinned client contract |
| WebSocket PubSub | Compatible | Full pinned subscription families; `SubscribeAccountWithOptionsAsync` / `SubscribeProgramWithOptionsAsync` include binary slices for supported servers and the exact legacy binary/base58/base64/jsonParsed-fallback/base64+zstd union; bounded multiplexing with 1:N fan-out for Agave-deduplicated subscription IDs, cancellation isolation, reconnect/replay, parsed program state, early signature receipt, and V1 block reads by default with explicit version overrides | None in the pinned client contract |
| Native AOT/trimming | Compatible | source-generated JSON, AOT annotations, package-consumer smoke app | None for managed paths; BLS native-RID execution is tracked separately above |

## Node and program availability

SolSharp 5.0.0 covers the 54 HTTP method names exposed by Agave 4.5.0. The historical release comparison
for 4.0.2 uses the original 53. Endpoint settings, provider policy and feature activations still matter.

- **RPC.** `getVatActiveSetRankMap` uses finalized state. An unavailable epoch yields a null value.
  An unmatched identity yields no validators and retains the full stake total. Leader schedules can
  use vote-account keys while filtering by node identity. Simulation returns parsed CPI by default
  and supports compiled indices through `innerInstructionsEncoding: "json"`.
- **Rewards and transaction metadata.** `amount` includes the optional `blockRewardAmount` component.
  Older nodes may omit the split and a null component differs from a reported zero. Reward types
  include `VATDebit` and `BlockRevenueSharing`. Typed block shortcuts request no block rewards.
  Use `GetBlockWithOptionsAsync` with `Rewards = true` for full block-level reward JSON.
  `loadedAccountsDataSize` is available on simulation results and is optional on transaction metadata
  in the development snapshot.
- **Subscription data.** Agave 4.4 and later support binary `dataSlice` on account and program
  subscriptions. Older servers may ignore it. A zero-length slice is distinct from an omitted one.
  Token-specific parsed encoders ignore slices. WebSocket `minContextSlot`, `withContext` and
  `sortResults` do not control the notification encoder. HTTP configuration remains separate.
- **Deprecated endpoints.** Agave 4.5 accepts `voteSubscribe` without producing events and treats
  `allWithVotes` as `all`. The client shares a route only after the server acknowledges both
  aliases with the same ID at equal commitment. Older providers may assign different IDs.
  The development snapshot removes both and six deprecated scans,
  `getProgramAccounts`, `getLargestAccounts`, `getSupply`, `getTokenLargestAccounts`,
  `getTokenAccountsByOwner` and `getTokenAccountsByDelegate`. Existing clients retain those methods
  for compatible providers. A successful fee estimate on Agave 4.5 does not establish blockhash validity.
- **V1.** Solana Message 6.0.0 permits an inline address count up to 255. SolSharp retains stricter
  validation of signature and instruction counts, heap settings and duplicate keys. Explicit local
  submission checks include the 4,096-byte transaction ceiling with every signature slot. The default
  account-lock limit is 64, or 96 with the corresponding feature active. The development 128-account
  limit needs both gates and does not increase the byte budget. SolSharp does not query these gates
  automatically or predict local node overrides.
- **Native and SPL.** `StakeProgram` retains legacy account lists. `StakeProgramCompact` targets the
  processor that accepts the shorter form. `StakeDelegation.GetActivationStatus` uses supplied history
  and a caller-selected rate transition. Vote V5 uses a separate 951-byte decoder. Agave 4.5 still
  targets V4 and rejects `DepositDelegatorRewards` even with the three required account metas. Legacy
  voting and tower instructions depend on the target cluster's migration state. Loader v3 interface
  9.0.0 removes trailing deploy, upgrade and close flags. SolSharp rejects unsupported buffer
  preservation and tombstoning requests. Optimized ATA creation and extended nested recovery require
  a compatible processor. The older ATA program rejects `CreateWithArgs`.
- **Token-2022.** All 24 data-bearing extension kinds have typed value readers across Rpc and Programs.
  Four markers use presence checks. The strict decoder covers 58 operations in 15 instruction families,
  requiring exact payload lengths and canonical flag bytes. The general classifier still exposes raw
  bytes when a typed extension cannot be produced. Fee, inverse fee, interest and scaled UI calculations
  run locally. Fixed-size allocation rejects variable-length token metadata. The account size derived
  from mint data uses the upstream type walk, which does not validate every extension value.
- **Wallet.** Standard mnemonic imports keep NFKD. If the runtime cannot normalize Unicode, these
  methods accept only ASCII. Historical imports explicitly select raw UTF-8. Both paths reject
  malformed UTF-16. SLIP-0010 segment indices accept only ASCII digits before the hardened suffix.
  `Signature.VerifyAll` checks each independent input with the existing Wallet verifier. It does not
  change Ed25519 acceptance rules, implement native batch verification or select SIMD-0376.

## Verification requirements

A row may be promoted to **Compatible** only when all applicable checks pass:

1. The implementation is compared with the pinned Rust source, including account order,
   signer/writable flags, discriminators, integer widths, optional-value encoding, limits,
   and sanitization behavior.
2. Money-critical wire data has an exact known-answer test from upstream or an independently
   generated Rust-compatible vector; a C# encode/decode round trip alone is insufficient.
3. Malformed input and boundary behavior are tested where the Rust implementation rejects it.
4. Every public API has XML documentation and follows the repository's nested-fixture test
   convention.
5. The complete solution builds with warnings as errors, all offline tests pass, formatting and
   diff checks are clean, package validation succeeds, and the AOT smoke app consumes the packed
   NuGet artifact.

## Explicit exclusions

The following Rust components are not SDK parity targets: validator/runtime execution,
Bank and AccountsDB, consensus/fork choice, gossip, Turbine/repair, TPU/QUIC services,
ledger/blockstore, snapshot creation, RPC server implementation, node-admin/deprecated
storage RPC methods, CLI binaries, test validators, and program processor code. SolSharp
constructs and decodes their public client contracts; it does not reproduce the Solana node.

Token-2022 zero-knowledge proof generation/verification and ElGamal ciphertext arithmetic are
also outside the current managed client boundary. SolSharp constructs their exact instruction,
POD, proof-location, and account-state contracts from caller-supplied cryptographic material; it
does not substitute a home-grown proof system. SIMD-0385 V1 support likewise describes the wire
contract only: activation remains a cluster feature gate controlled by validators.

BLS same-message aggregation is exposed only through proof-of-possession-verified public-key wrappers.
The pinned SDK's distinct-message screening path is consensus-oriented and deliberately is not presented
as a general application-security primitive by SolSharp.

Deprecated compatibility artifacts are not promoted as current application APIs: the Stake
`Redelegate` variant was deprecated before activation and has no builder, while the legacy Fees,
Rewards, and RecentBlockhashes sysvar addresses remain available for wire identification without new
typed state decoders. Current Stake operations and nondeprecated sysvar states are covered above.
