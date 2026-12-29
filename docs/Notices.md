# Attribution and scope

No project-wide license has been specified for PQC Hardware File Vault. The following notices apply to their respective components.

The self-contained Windows x64 package includes .NET and Windows Desktop 10.0.16. See the [.NET license](Dotnet-LICENSE.txt), [Windows Desktop license](WindowsDesktop-LICENSE.txt) and [third-party notices](Third-Party-Notices.txt).

The National Institute of Standards and Technology (NIST) supplies the [ACVP vectors](https://github.com/usnistgov/ACVP-Server/tree/3adf0837732eab0f801b387692b2db2166687208/gen-val/json-files). See the [complete NIST notice](NIST-ACVP-Notice.txt). On 2026-12-29 we verified the reduced fixtures in Source/tests against group 3, case 51 of each internalProjection.json. Each fixture retains the source URL and case identifiers, the published input (ML-KEM d concatenated with z, or ML-DSA seed) and a SHA-256 digest of the public key (ek or pk) in place of the full response. These public test values are used only by the test project. No endorsement or certification is implied.

The HKDF test uses [RFC 5869, Appendix A.1](https://www.rfc-editor.org/rfc/rfc5869#appendix-A.1). The icon is drawn by the project's [WPF script](../Source/Resources/Icon.ps1).
