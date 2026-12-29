using System.Runtime.InteropServices;
Console.WriteLine($"{RuntimeInformation.OSDescription} / {RuntimeInformation.FrameworkDescription} / {RuntimeInformation.ProcessArchitecture}");
Console.WriteLine(Probe.Status());
Probe.Run();
Console.WriteLine("PASS KEM1024 64 / DSA87 32 / HKDF512 / AES256GCM");
Console.WriteLine($"API {WebAuthNGetApiVersionNumber()} Hello HRESULT {WebAuthNIsUserVerifyingPlatformAuthenticatorAvailable(out int ok):X8} available {ok}");
[DllImport("webauthn.dll")] static extern uint WebAuthNGetApiVersionNumber();
[DllImport("webauthn.dll")] static extern int WebAuthNIsUserVerifyingPlatformAuthenticatorAvailable(out int available);
