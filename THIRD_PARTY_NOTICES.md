# Third-party notices and compatibility sources

SolSharp is an independently written C# implementation. It does not bundle Rust binaries
or source code from the projects below. Their public wire formats, data layouts, validation
rules, and known-answer vectors are used as the authoritative compatibility contracts for
SolSharp.

The following repositories are licensed under the
[Apache License 2.0](https://www.apache.org/licenses/LICENSE-2.0):

| Project | Copyright holder/project | Source revision used for compatibility |
| --- | --- | --- |
| [Solana SDK](https://github.com/anza-xyz/solana-sdk) | Anza and Solana contributors | `ec7a0467e268774b724d55120ad952b518f27d64` |
| [Agave](https://github.com/anza-xyz/agave) | Anza and Solana contributors | `ab6553293094e59dee7d3e7c928c7fa1023d0684` |
| [SPL Token](https://github.com/solana-program/token) | Solana Program Library contributors | `dbd89438108fda6ac40866d1ccfbb85f2e7436d4` |
| [SPL Token-2022](https://github.com/solana-program/token-2022) | Solana Program Library contributors | `6d87d47d6bbde19a02521164edd72d246c5736a7` |
| [Associated Token Account](https://github.com/solana-program/associated-token-account) | Solana Program Library contributors | `5ef2d950ccdebb35a73c77e8008910cf15a87a5f` |
| [Address Lookup Table](https://github.com/solana-program/address-lookup-table) | Solana Program Library contributors | `8ebd5f4964454bc6b86d86ff191702d33c52490b` |
| [System Program](https://github.com/solana-program/system) | Solana Program Library contributors | `8c47b48e8e129ab195db3e3d2a8334dd8bbd94aa` |

The optional transaction freshness configuration additionally follows Agave commit
[`f46e7976fd37d2fc5eea919d5b28bb5ff7fd17e9`](https://github.com/anza-xyz/agave/commit/f46e7976fd37d2fc5eea919d5b28bb5ff7fd17e9):
`getTransaction.minContextSlot` and `getSignatureStatuses.commitment/minContextSlot`. The following
revisions apply to the indicated contracts in SolSharp 5.0.0. The original revisions remain the
historical published 4.0.2 baseline and the basis for unchanged behavior. Development-source contracts
do not establish availability on a stable node or activation on a cluster; see the
[compatibility matrix](docs/RUST_PARITY.md) and [4.x migration guide](docs/USAGE.md#upgrading-from-4x).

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

The original Token-2022 pin resolves the following interface contracts. Versions below come from
that checkout's `Cargo.lock` (rather than from a floating documentation page):

| Interface contract | Resolved version used for compatibility |
| --- | --- |
| `spl-token-interface` | `3.0.0` |
| `spl-token-2022-interface` | `3.1.1` |
| `spl-token-group-interface` | `0.7.2` |
| `spl-token-metadata-interface` | `1.0.1` |
| `spl-transfer-hook-interface` | `2.1.0` |
| `spl-tlv-account-resolution` | `0.11.1` |
| `solana-zk-elgamal-proof-interface` | `0.1.3` |
| `solana-zk-sdk-pod` | `0.1.2` |
| `spl-elgamal-registry-interface` | `0.2.1` |

The lock file also contains older interface versions used by ancillary workspace packages;
the table records the base contracts implemented by SolSharp. Exact package checksums
remain reproducible from the pinned checkout's lock file. Tests that quote a small upstream
byte vector identify the originating contract in their name or surrounding documentation.

## BLS runtime dependency

SolSharp's optional-in-use BLS12-381 key and signature API is backed by
[`Nethermind.Crypto.Bls` 1.1.0](https://www.nuget.org/packages/Nethermind.Crypto.Bls/1.1.0),
an MIT-licensed .NET binding at repository commit
[`77442f26c7ee4bb46b3c12e7120c6325baa0f2e3`](https://github.com/NethermindEth/blst-bindings/tree/77442f26c7ee4bb46b3c12e7120c6325baa0f2e3).
That package carries native [Supranational `blst`](https://github.com/supranational/blst)
binaries, copyright Supranational LLC, licensed under Apache-2.0. Its package SHA-256 is
`10d8b2438a9a4112b784750ce66eefc7a4ddbe9458931703cc86ec590c544408`.

Version 1.1.0 supplies native assets for Linux x64/arm64, macOS x64/arm64, and Windows x64.
It does not supply win-arm64, musl, mobile, or browser assets; applications that call the BLS
API therefore need one of the packaged native RIDs. The rest of SolSharp remains managed and
does not load `blst` unless a BLS operation is used.

SolSharp itself is licensed under the MIT License. Nothing in this notice implies endorsement
by Anza, the Solana Foundation, or the maintainers of the referenced projects. SolSharp is not
an official Anza or Solana Foundation product.
