using Jinnangdai.Common.Security;
using Jinnangdai.Common.Installation;
using System.Reflection;

string installation = File.ReadAllText("artifacts/v102-release-audit-path.txt").Trim();
installation = Path.Combine(installation, "upgrade");
string cache = RuntimeCachePreparer.Prepare(installation, Path.Combine(Path.GetDirectoryName(installation)!, "runtime-cache"));
if (AssemblyName.GetAssemblyName(Path.Combine(installation, "Jinnangdai.Resources.dll")).Name != "Jinnangdai.Resources") throw new Exception("Invalid assembly.");
if (Directory.EnumerateFiles(installation, "*", SearchOption.AllDirectories).Any(p => RuntimeResourceArchive.IsNativeResource(Path.GetRelativePath(installation, p)))) throw new Exception("Loose native or language resource.");
string xbf = Path.Combine(cache, "Views/MainWindow.xbf");
byte[] compiled = File.ReadAllBytes(xbf);
File.WriteAllText(xbf, "damaged cache");
RuntimeCachePreparer.Prepare(installation, Path.GetDirectoryName(cache));
if (!File.ReadAllBytes(xbf).SequenceEqual(compiled)) throw new Exception("Cache did not repair.");
string dll = Path.Combine(installation, "Jinnangdai.Resources.dll");
byte[] original = File.ReadAllBytes(dll);
try
{
    using (var output = File.OpenWrite(dll)) { output.Position = output.Length - 1; output.WriteByte((byte)(original[^1] ^ 1)); }
    try { RuntimeCachePreparer.Prepare(installation, Path.GetDirectoryName(cache)); throw new Exception("Corrupt installation used previous cache."); }
    catch (InvalidDataException) { }
}
finally { File.WriteAllBytes(dll, original); }
ReleasePackage.Validate(installation);
Console.WriteLine($"RESOURCE_AUDIT_OK native-files-in-user-cache={Directory.EnumerateFiles(cache, "*", SearchOption.AllDirectories).Count(p => RuntimeResourceArchive.IsNativeResource(Path.GetRelativePath(cache, p)))}");
