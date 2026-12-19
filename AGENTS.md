# SolSharp contributor and agent guide

Status: 5.0.0. See the [4.x migration guide](docs/USAGE.md#upgrading-from-4x) and [changelog](CHANGELOG.md) for compatibility changes.

SolSharp is a .NET 10 client SDK for Solana. Use [the compatibility matrix](docs/RUST_PARITY.md) for exact upstream revisions, known differences and scope. Consult the corresponding Rust implementation and test vectors when a wire contract changes. Distinguish source support from node version, server configuration and cluster activation.

## Working in Rider

Use **Rider MCP whenever possible** during development. Identify the open solution containing `SolSharp.sln` and pass its directory as `rootFolder` to tools that accept it. The parent workspace may also contain upstream checkouts.

- Use symbol search, declarations and find-usages to understand callers before an API change. Prefer Rider refactorings for cross-file renames and signature changes when available. Review the resulting diff.
- Use file and project diagnostics on the affected code, and focused offline tests where the integration supports the correct filter. Keep changes scoped to the task.
- If Rider MCP is unavailable, the wrong solution is open, or a tool does not support the operation, continue with source search and the pinned .NET CLI. IDE analysis complements the build, analyzers and CI checks below. Never require an IDE on CI.

## Build and verification

**Framework policy.** Keep SolSharp, tests, samples and benchmarks on `net10.0` and the .NET 10 SDK. A migration to .NET 11 is not currently planned. Continue .NET 10 servicing updates using the lock-file procedure below. Revisit the target framework only when the project owner changes this decision.

Run from the directory containing `SolSharp.sln`. `dotnet --version` must match [global.json](global.json) exactly. If PATH selects another installation, follow [development setup](CONTRIBUTING.md#development-setup). Keep `rollForward` disabled.

```bash
dotnet restore SolSharp.sln --locked-mode -p:NuGetAuditMode=all -warnaserror
dotnet build SolSharp.sln --no-restore --configuration Release -warnaserror
dotnet format SolSharp.sln --no-restore --verify-no-changes --severity info
dotnet test SolSharp.sln --no-build --configuration Release --filter "TestCategory!=Integration"
benchmarks=benchmarks/SolSharp.Benchmarks/SolSharp.Benchmarks.csproj
dotnet restore "$benchmarks" --locked-mode -p:NuGetAuditMode=all -warnaserror
dotnet build "$benchmarks" --no-restore --configuration Release -warnaserror
dotnet format "$benchmarks" --no-restore --verify-no-changes --severity warn
```

- Run the core gates above before pushing. [The pre-push hook](.githooks/pre-push) runs them when enabled with `git config core.hooksPath .githooks`. Benchmarks are outside the solution. A clean build or `--no-incremental` catches warnings hidden by incremental builds.
- [CI](.github/workflows/ci.yml) also checks merged coverage against its floor and both README claims, validates the packed API, and publishes and runs the packed Native AOT consumer. Use those checks for public API, serialization, dependency and packaging changes. Never lower gates to hide a failure.
- **An unfiltered test run includes live network operations and devnet writes.** Use the offline filter above by default. It includes deterministic tests from the integration assembly. Run live tests only when requested. See [manual test commands](README.md#build--test) for endpoint overrides and strict mode. Keep write fixtures nonparallel, tagged `Integration` and `DevnetWrite`, and on devnet only. Preserve rate limits. CI and release run offline, and release rejects skipped or inconclusive offline results.

## Architecture and invariants

| Project | Owns | Project dependencies |
| --- | --- | --- |
| `SolSharp.Core` | Primitives, codecs, constants, sysvar state and Core JSON. No I/O or crypto engine. SimpleBase is the only runtime package. | None |
| `SolSharp.Wallet` | Keys, signatures, verification, signer contracts, derivation and signed off-chain messages | Core |
| `SolSharp.Rpc` | HTTP JSON-RPC, WebSocket streaming, models, transport and DI | Core |
| `SolSharp.Programs` | Native and SPL clients, PDA/ATA derivation, account layouts, messages and transactions | Core, Wallet |
| `SolSharp` | Packable facade bundling all four DLLs and XML documentation | All four |

- Preserve the dependency direction and keep folders aligned with namespaces. Use `internal` by default. Expose a public type for a real consumer contract and preserve source and binary compatibility across a major release line.
- Keep `PublicKey` and `Hash` distinct. Preserve inline value semantics, defensive copying and allocation-free byte paths. The PDA curve check has Solana-specific encoding semantics. Do not substitute signature-key validation for it.
- Treat wire layouts as independent contracts. SPL account `Pack` uses fixed-size option slots. SPL instruction options and Borsh have different encodings. Preserve account order, signer and writable flags, discriminator widths, endianness and length bounds. Check untrusted sizes before allocating.
- Preserve legacy, v0 and SIMD-0385 V1 ordering, lookup rules and signature framing. V1 keeps addresses inline and writes the message before its signatures. Missing V1 compute and loaded-data limits mean zero. Set deliberate limits in examples. Keep wire parsing distinct from cluster admission.
- Default transaction and block reads and block subscriptions advertise version 1. Preserve numeric overrides and explicit `null` in full options. Null omits the field. Signatures-only blocks are not version-filtered by Agave.
- All production JSON uses source generation. Use `RpcJson.Options` with `SolanaJsonContext` and `CoreJsonContext`, and `SolanaJsonSerializer.Options` for Core primitives. Register every RPC response, subscription and batch root, exact runtime type of boxed request parameters, and type obtained inside a converter through `GetTypeInfo<T>()`. Materialize collections in their registered shapes. Avoid anonymous request objects and reflection fallbacks.
- Keep attributed converters constructible by their source-generated context. Core wire primitives must retain their exact representations under default serializer options too. Treat trim and AOT warnings as failures.

## Implementation and documentation

- Use English throughout the repository and modern stable C# 14 targeting `net10.0`. Follow [.editorconfig](.editorconfig), [stylecop.json](stylecop.json) and [Directory.Build.props](Directory.Build.props). Prefer file-scoped namespaces, inferred locals, collection expressions, primary constructors and pattern matching where appropriate. No preview syntax.
- **Never use `ConfigureAwait`**, including in tests. [BannedSymbols.txt](BannedSymbols.txt) enforces this rule.
- Keep attributes on separate lines. Group members by kind (fields, constructors, finalizers, delegates, events, enums, interfaces, properties, indexers, conversions, operators, methods, nested types), then access (public through private), then the configured modifier precedence. Never split public methods with private helpers.
- Explain non-obvious constraints or deliberate deviations in comments. Avoid narration, history, benchmark results and filler in source. Put history in the changelog.
- Every public member needs full XML documentation and tests. Include summaries, all parameters and type parameters, returns where applicable, and exceptions. Document availability and compatibility boundaries.
- For each user-facing change, update [USAGE](docs/USAGE.md) with a runnable example checked against real signatures and models, [README](README.md) with matching features, wire methods or layout, and [CHANGELOG](CHANGELOG.md) under Unreleased. Update the usage contents for new sections. Update [the package README](README.nuget.md) when its claims or quick start change.
- Keep [RUST_PARITY](docs/RUST_PARITY.md) and [third-party notices](THIRD_PARTY_NOTICES.md) synchronized for new source revisions. Scope each additional pin to the contracts actually verified. Preserve historical release notes and distinguish unreleased APIs from the NuGet baseline.

## Tests

- Use NUnit and FluentAssertions. Use NSubstitute only for real collaborators. Put tests under the corresponding project with one nested fixture per method, e.g. `public static class XTests { [TestFixture] public sealed class Method { ... } }`. Test names may use `Method_Scenario_Expectation`. Use an explicit discard for constructor exception tests.
- Mark phases with `// Arrange`, `// Act`, `// Assert` or combine the last two as `// Act & Assert` for one fluent expression. Omit labels on expression-bodied or single-statement test cases where there is nothing to separate.
- Cover each request shape, distinct response or parse branch, boundary and malformed input. Use exact upstream or independently generated known-answer vectors for signing, transaction bytes, program layouts and address derivation. A local round trip alone cannot establish interoperability.
- Use deterministic FsCheck replay seeds and bounded case counts and input sizes for hostile inputs. Keep the tests independent of network access, user keys and machine state.

## Security and releases

- Never commit secrets, log sensitive inputs or send private keys to a provider. Sign through `ISigner`. Verify instructions, recipients and amounts, and simulate before sending funds. A signed off-chain message has no on-chain authority.
- Use vetted backends in Wallet. Keep Ed25519 on Bouncy Castle, retain the documented verification boundary, and zero secret buffers. Keep BLS12-381 on Nethermind.Crypto.Bls / blst with strict canonical subgroup checks, infinity rejection, vote-bound proofs and proof-of-possession checks before same-message aggregation. Keep native RID claims in sync with the packaged assets.
- Preserve the facade's manually synchronized runtime dependencies, embedded PDBs, bundled assemblies and XML. Keep all NuGet graphs locked. When changing the SDK pin, update `global.json`, regenerate solution and separate benchmark locks with `--force-evaluate`, and synchronize ILLink and ILCompiler in the packed smoke lock template. Check all affected graphs for shared package changes.
- For a release, update the package version, release notes, previous stable API baseline, release documentation, package links and status above. Before pushing a release branch or tag, force a fresh advisory audit of both graphs. Run `dotnet sdk check` and require both the pinned SDK and its runtime to be up to date. Known vulnerabilities block release. Fix them at source without suppressions or bypasses.

```bash
dotnet restore SolSharp.sln --force --locked-mode -p:NuGetAudit=true -p:NuGetAuditMode=all -p:NuGetAuditLevel=low -warnaserror
dotnet restore benchmarks/SolSharp.Benchmarks/SolSharp.Benchmarks.csproj --force --locked-mode -p:NuGetAudit=true -p:NuGetAuditMode=all -p:NuGetAuditLevel=low -warnaserror
dotnet sdk check
```

- Follow [the release workflow](.github/workflows/release.yml) for the packed consumer and publication. Render the packed lock outside the project using the exact package version and hash. Reuse it for Native AOT publish with implicit locked restore. Preserve the staged, attested package on retries because repacking can produce different bytes.
