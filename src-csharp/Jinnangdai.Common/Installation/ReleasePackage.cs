using System.Security.Cryptography;
using System.Text.Json;

namespace Jinnangdai.Common.Installation;

public static class ReleasePackage
{
    public const string ManifestName = "release-manifest.json";
    private sealed record Entry(string Path, long Bytes, string Sha256);
    private sealed record Manifest(int Schema, string Version, Entry[] Files);
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private static readonly string[] Required = ["Jinnangdai.exe", "Jinnangdai.Client.exe", "Jinnangdai.Resources.dll", "Jinnangdai.Common.dll", "Jinnangdai.Client.runtimeconfig.json", "Jinnangdai.Client.deps.json"];
    // WindowsAppSDK 1.7.260224002 SelfContained.targets explicitly copies
    // these runtime dependency manifests. Do not allow arbitrary JSON/globs.
    private static readonly HashSet<string> SdkWorkloadFiles = new(StringComparer.Ordinal)
        { "workloads.json", "workloads.365.json", "workloads.j32.json", "workloads.lnl.json", "workloads.qnn.json", "workloads.stx.json" };
    public static bool IsRuntimeFile(string relativePath)
    {
        if (InstallPayloadPolicy.IsForbidden(relativePath)) return false;
        if (Security.RuntimeResourceArchive.IsNativeResource(relativePath)) return false;
        string name = Path.GetFileName(relativePath);
        if (name == "trial-flavor.txt" && relativePath == name) return true;
        if (name.Contains(".Tests", StringComparison.OrdinalIgnoreCase) || name.Contains(".Packager", StringComparison.OrdinalIgnoreCase) || name.Contains(".WebViewSmoke", StringComparison.OrdinalIgnoreCase) || name.Equals("Installer.exe", StringComparison.OrdinalIgnoreCase)) return false;
        if (name.Equals("Jinnangdai.Core.dll", StringComparison.OrdinalIgnoreCase)) return false;
        if (relativePath == name && SdkWorkloadFiles.Contains(name)) return true;
        if (name is "Jinnangdai.exe" or "Jinnangdai.Client.exe" or "RestartAgent.exe" or ManifestName or "Jinnangdai.Client.deps.json" or "Jinnangdai.Client.runtimeconfig.json" or "LICENSE.txt" or "ThirdPartyNotices.txt") return true;
        return Path.GetExtension(name).ToLowerInvariant() is ".dll" or ".ico" or ".png";
    }

    public static void WriteManifest(string directory)
    {
        InstallPayloadPolicy.ValidateDirectory(directory);
        var entries = Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Where(p => Path.GetFileName(p) != ManifestName)
            .Select(path =>
            {
                string relative = Path.GetRelativePath(directory, path).Replace('\\', '/');
                if (!IsRuntimeFile(relative)) throw new InvalidDataException("发布目录包含非运行文件：" + relative);
                using var stream = File.OpenRead(path);
                return new Entry(relative, stream.Length, Convert.ToHexString(SHA256.HashData(stream)));
            }).OrderBy(e => e.Path, StringComparer.Ordinal).ToArray();
        File.WriteAllText(Path.Combine(directory, ManifestName), JsonSerializer.Serialize(new Manifest(1, ClientVersionInfo.RawVersion, entries), Options));
        Validate(directory);
    }

    public static void Validate(string directory)
    {
        InstallPayloadPolicy.ValidateDirectory(directory);
        var manifest = ReadManifest(directory);
        if (manifest.Schema != 1 || manifest.Files.Length is < 6 or > 5000) throw new InvalidDataException("发布清单无效。");
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in manifest.Files)
        {
            if (!IsRuntimeFile(entry.Path) || entry.Path == ManifestName || !paths.Add(entry.Path)) throw new InvalidDataException("发布清单包含禁止或重复路径。");
            string path = Path.Combine(directory, entry.Path);
            using var stream = File.OpenRead(path);
            if (stream.Length != entry.Bytes || !Convert.ToHexString(SHA256.HashData(stream)).Equals(entry.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("发布文件损坏：" + entry.Path);
        }
        foreach (var path in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(directory, path).Replace('\\', '/');
            if (relative != ManifestName && !paths.Contains(relative)) throw new InvalidDataException("发布目录包含清单外文件：" + relative);
        }
        foreach (string required in Required) if (!paths.Contains(required)) throw new InvalidDataException("缺少运行组件：" + required);
    }

    private static Manifest ReadManifest(string directory)
    {
        string path = Path.Combine(directory, ManifestName);
        if (new FileInfo(path).Length > 2 * 1024 * 1024) throw new InvalidDataException("发布清单过大。");
        return JsonSerializer.Deserialize<Manifest>(File.ReadAllText(path)) ?? throw new InvalidDataException("发布清单为空。");
    }

    private static Dictionary<string, string> LegacyFiles(string resourceDirectory)
    {
        try
        {
            using var document = JsonDocument.Parse(Security.ResourceAssemblyLoader.ReadEncrypted(resourceDirectory, "Legacy"));
            return document.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!, StringComparer.OrdinalIgnoreCase);
        }
        catch { return new(StringComparer.OrdinalIgnoreCase); }
    }

    private static bool MatchesHash(string path, string expected)
    {
        using var input = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(input)).Equals(expected, StringComparison.OrdinalIgnoreCase);
    }

    private static readonly HashSet<string> RetiredPayloads = new(StringComparer.OrdinalIgnoreCase)
        { "Jinnangdai.Core.bin", "payload.dat", "languages.dat", "Microsoft.UI.Xaml/Assets/map.html" };
    private static bool IsRetiredResource(string relative) => Security.RuntimeResourceArchive.IsNativeResource(relative) || RetiredPayloads.Contains(relative);

    public static void PreflightTarget(string directory, string? resourceDirectory = null)
    {
        if (!Directory.Exists(directory)) return;
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("目标目录不能是链接。");
        var legacy = LegacyFiles(resourceDirectory ?? directory);
        var legacyUi = InstallerMaintenance.VerifyLegacyUiAssets(directory);
        var pending = new Stack<string>();
        pending.Push(Path.GetFullPath(directory));
        while (pending.TryPop(out var folder))
        foreach (string path in Directory.EnumerateFileSystemEntries(folder))
        {
            string relative = Path.GetRelativePath(directory, path);
            var attributes = File.GetAttributes(path);
            bool oldUi = relative.Replace('\\', '/') is "UI" or "UI/assets" || legacyUi.ContainsKey(relative.Replace('\\', '/'));
            if ((attributes & FileAttributes.ReparsePoint) != 0 || !oldUi && InstallPayloadPolicy.IsForbidden(relative, (attributes & FileAttributes.Directory) != 0))
                throw new InvalidDataException("目标目录包含工程文件、用户数据或链接，请选择干净目录：" + relative);
            if ((attributes & FileAttributes.Directory) != 0) pending.Push(path);
            else if (IsRetiredResource(relative.Replace('\\', '/')) &&
                (!legacy.TryGetValue(relative.Replace('\\', '/'), out var hash) || !MatchesHash(path, hash)))
                throw new InvalidDataException("目标目录存在无法确认归属的旧资源，请选择干净目录：" + relative);
        }
    }

    // Only known files emitted by previous client packages are retired.
    public static void RetireLegacyAssets(string directory)
    {
        if (!File.Exists(Path.Combine(directory, "Jinnangdai.Resources.dll"))) return;
        string backup = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "jinnangdai-micro", "retired-assets", Guid.NewGuid().ToString("N"));
        foreach (var entry in LegacyFiles(directory))
        {
            if (InstallPayloadPolicy.IsForbidden(entry.Key) || !IsRetiredResource(entry.Key)) continue;
            string path = Path.Combine(directory, entry.Key);
            if (!File.Exists(path) || !MatchesHash(path, entry.Value)) continue;
            string target = Path.Combine(backup, entry.Key);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Move(path, target);
            string? parent = Path.GetDirectoryName(path);
            while (parent != null && !Path.GetFullPath(parent).Equals(Path.GetFullPath(directory), StringComparison.OrdinalIgnoreCase) &&
                !Directory.EnumerateFileSystemEntries(parent).Any())
            {
                Directory.Delete(parent);
                parent = Path.GetDirectoryName(parent);
            }
        }
    }

    public static void WriteInstallerInclude(string directory, string output)
    {
        Validate(directory);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        var files = ReadManifest(directory).Files.Select(e => e.Path).Append(ManifestName);
        string policyPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output))!, "release-policy.iss");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(policyPath)!, "install-maintenance.json"),
            JsonSerializer.Serialize(new { Schema = 1, Version = ClientVersionInfo.RawVersion,
                RetiredFiles = LegacyFiles(directory).Where(e => IsRetiredResource(e.Key)).ToDictionary(e => e.Key, e => e.Value) }, Options));
        string extensions = "|" + string.Join("|", InstallPayloadPolicy.ForbiddenExtensions) + "|";
        string names = "|" + string.Join("|", InstallPayloadPolicy.ForbiddenNames.Select(n => n.ToLowerInvariant())) + "|";
        string directories = "|" + string.Join("|", InstallPayloadPolicy.ForbiddenDirectories.Select(n => n.ToLowerInvariant())) + "|";
        string legacyChecks = string.Join(Environment.NewLine, LegacyFiles(directory).Where(e => IsRetiredResource(e.Key))
            .Select(e => $"  if CompareText(Relative, '{e.Key}') = 0 then begin Result := CompareText(GetSHA256OfFile(Filename), '{e.Value}') = 0; Exit; end;"));
        string appConstant = "{app}";
        File.WriteAllText(policyPath, $"""
function IsKnownLegacyResource(Filename: String): Boolean;
var
  Relative: String;
begin
  Result := False;
  Relative := Copy(Filename, Length(AddBackslash(ExpandConstant('{appConstant}'))) + 1, MaxInt);
  StringChangeEx(Relative, '\', '/', True);
{legacyChecks}
end;

function ReleaseNameForbidden(Name: String; IsDirectory: Boolean): Boolean;
begin
  Name := Lowercase(Name);
  if IsDirectory then
    Result := Pos('|' + Name + '|', '{directories}') > 0
  else
    Result := ((Pos('|' + ExtractFileExt(Name) + '|', '{extensions}') > 0) and (Name <> 'crash.log')) or
      (Pos('|' + Name + '|', '{names}') > 0) or (Pos('vault_credentials.db', Name) = 1);
end;

function IsPackedResource(Relative: String): Boolean;
var
  Folder, Part: String;
  Separator, I: Integer;
begin
  StringChangeEx(Relative, '\', '/', True);
  Relative := Lowercase(Relative);
  Result := (Pos('|' + ExtractFileExt(Relative) + '|', '|.pri|.xbf|.winmd|.mui|') > 0) or
    (Relative = 'languages.dat') or (Relative = 'payload.dat') or (Relative = 'jinnangdai.core.bin') or
    (Relative = 'microsoft.ui.xaml/assets/map.html');
  if Result or (ExtractFileExt(Relative) <> '.dll') then Exit;
  Separator := Pos('/', Relative);
  if Separator = 0 then Exit;
  Folder := Copy(Relative, 1, Separator - 1);
  Separator := Pos('-', Folder);
  if Separator = 0 then Separator := Length(Folder) + 1;
  Part := Copy(Folder, 1, Separator - 1);
  if (Length(Part) < 2) or (Length(Part) > 3) or (Part = 'bin') or (Part = 'obj') or (Part = 'src') then Exit;
  for I := 1 to Length(Part) do if (Part[I] < 'a') or (Part[I] > 'z') then Exit;
  Delete(Folder, 1, Separator);
  while Folder <> '' do
  begin
    Separator := Pos('-', Folder);
    if Separator = 0 then Separator := Length(Folder) + 1;
    Part := Copy(Folder, 1, Separator - 1);
    if (Length(Part) < 2) or (Length(Part) > 8) then Exit;
    for I := 1 to Length(Part) do
      if ((Part[I] < 'a') or (Part[I] > 'z')) and ((Part[I] < '0') or (Part[I] > '9')) then Exit;
    Delete(Folder, 1, Separator);
  end;
  Result := True;
end;

function IsLegacyUiFile(Filename: String): Boolean;
var
  Relative, Name, Ext: String;
  I: Integer;
begin
  Relative := Lowercase(Copy(Filename, Length(AddBackslash(ExpandConstant('{appConstant}'))) + 1, MaxInt));
  StringChangeEx(Relative, '\', '/', True);
  Result := Relative = 'ui/index.html';
  if Result or (Pos('ui/assets/', Relative) <> 1) then Exit;
  Name := Copy(Relative, Length('ui/assets/') + 1, MaxInt);
  Ext := ExtractFileExt(Name);
  if Pos('|' + Ext + '|', '|.js|.css|.woff2|.png|.svg|') = 0 then Exit;
  Delete(Name, Length(Name) - Length(Ext) + 1, Length(Ext));
  if Name = '' then Exit;
  for I := 1 to Length(Name) do
    if ((Name[I] < 'a') or (Name[I] > 'z')) and ((Name[I] < '0') or (Name[I] > '9')) and
      (Name[I] <> '_') and (Name[I] <> '-') then Exit;
  Result := True;
end;

function FindEngineeringFile(Folder: String): String;
var
  Item: TFindRec;
  Child: String;
begin
  Result := '';
  if not DirExists(Folder) then Exit;
  if FindFirst(Folder + '\*', Item) then
  try
    repeat
      if (Item.Name <> '.') and (Item.Name <> '..') then
      begin
        Child := Folder + '\' + Item.Name;
        if ((Item.Attributes and $400) <> 0) or
          (ReleaseNameForbidden(Item.Name, (Item.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0) and
            (((Item.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0) or (not IsLegacyUiFile(Child)))) then
        begin
          Result := Child;
          Exit;
        end;
        if ((Item.Attributes and FILE_ATTRIBUTE_DIRECTORY) = 0) and
          IsPackedResource(Copy(Child, Length(AddBackslash(ExpandConstant('{appConstant}'))) + 1, MaxInt)) and
          (not IsKnownLegacyResource(Child)) then
        begin
          Result := Child;
          Exit;
        end;
        if (Item.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 then Result := FindEngineeringFile(Child);
        if Result <> '' then Exit;
      end;
    until not FindNext(Item);
  finally
    FindClose(Item);
  end;
end;
""", new System.Text.UTF8Encoding(true));
        using var writer = new StreamWriter(output, false, new System.Text.UTF8Encoding(true));
        foreach (string relative in files)
        {
            string source = Path.GetFullPath(Path.Combine(directory, relative));
            string folder = Path.GetDirectoryName(relative.Replace('/', '\\')) ?? "";
            writer.WriteLine($"Source: \"{source}\"; DestDir: \"{{app}}{(folder.Length == 0 ? "" : "\\" + folder)}\"; Flags: ignoreversion");
        }
    }
}
