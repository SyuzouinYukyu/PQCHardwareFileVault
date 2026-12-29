# v1.0.1 release verification · 公開用検証概要

**Automated checks on Windows x64 · 2026-12-29**  
The new build used synthetic files, public test vectors and mock authenticators. No hardware enrollment or real recovery kit was required. See the separate [v1.0.0 Windows hardware results](Acceptance.md).

| Check · 検査 | Result · 結果 |
|---|---|
| Release build | .NET SDK 10.0.405, runtime 10.0.16, self-contained win-x64, single EXE, 0 errors / 0 warnings |
| Base suite | 44 passed, 0 failed, 1 skipped (no privilege to create a symbolic link) |
| GUI and settings | 4 passed, 8 pages, 9–17 pt text, INI persistence, layout at 96 DPI and active-batch updates |
| Large file | 1 passed, 5 GiB, SHA-512 match for original and restored data, cancellation left no published output |
| Cross-version checks | 24 passed, both directions, normal and emergency decryption |
| Executable | Window title, About warnings and version, shell and window icons, default INI and relocation verified |
| Package | ZIP extracted, file digests verified, extracted EXE launched and About checked |

The first restricted run failed at the child process exit check for junction/hard-link setup. The full base suite was rerun in a regular Windows session with the same binaries. That case passed. The symbolic-link case remained skipped. Rejection checks cover tampering, truncation, incorrect recovery data and missing or changed simulated factors.

The interoperability check used the product assemblies from the two single-file distributions. A synthetic v1.0.0 profile, matching kit and mock factors were reused in v1.0.1 without re-enrollment. Each direction restored the original name and bytes at lengths 0, 1, 4 MiB − 1, 4 MiB, 4 MiB + 1 and 8 MiB + 241. The release-only harness was separate from the repository test suite. The container, key handling, WebAuthn, storage, batch and settings source files matched v1.0.0 byte for byte.

The standard suite can be run using [the build instructions](../README.md#build-and-review). This is an engineering check. No independent security audit, real-device acceptance rerun, second-PC recovery or Hello-only loss test has been conducted for this build. The original INI discrepancy remains unexplained.

新版の自動試験は計49件合格、失敗0件、権限不足によりシンボリックリンク1件を省略しました。制限環境の初回実行で失敗したジャンクション・ハードリンク試験は、同じバイナリを通常環境で再実行して合格しました。別途、両版の配布 EXE 内の製品 DLL に対し、合成データで双方向の通常復号・緊急回復計24件を確認しました。実認証器による新版の実機受入は未実施です。

| Artifact | Bytes | SHA-256 |
|---|---:|---|
| EXE | 116,513,036 | `7ADAC0A1BB264089709B4536595C5C3BD1850D0778C99ABEE64D67120838D135` |
| ZIP | 46,217,341 | `B75371ED2856C2864DFECED51BF93B6A3AFA715EAA9CF39D8576F743490FD7B1` |
