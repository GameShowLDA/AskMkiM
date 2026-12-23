using System.IO.Compression;
using System.Text;
using System.Text.Json;
using AskMkiM.Updater.Core;
using AskMkiM.Updater.Core.Models;

namespace AskMkiM.Updater.Core.Tests;

public sealed class UpdatePackageTests
{
  [Fact]
  public void VersionComparer_BlocksIdenticalBuild()
  {
    var current = new ApplicationVersionInfo("AskMkiM.exe", "1.2.0", "1.2.0+same");
    var update = new UpdateManifest { Version = "1.2.0", BuildIdentifier = "1.2.0+same" };

    Assert.NotEmpty(ApplicationVersionComparer.GetBlockingReason(current, update));
  }

  [Fact]
  public void VersionComparer_BlocksOlderVersion()
  {
    var current = new ApplicationVersionInfo("AskMkiM.exe", "2.0.0", "2.0.0+current");
    var update = new UpdateManifest { Version = "1.9.0", BuildIdentifier = "1.9.0+old" };

    Assert.NotEmpty(ApplicationVersionComparer.GetBlockingReason(current, update));
  }

  [Fact]
  public void VersionComparer_AllowsNewBuildWithSameProductVersion()
  {
    var current = new ApplicationVersionInfo("AskMkiM.exe", "1.2.0", "1.2.0+old");
    var update = new UpdateManifest { Version = "1.2.0", BuildIdentifier = "1.2.0+new" };

    Assert.Empty(ApplicationVersionComparer.GetBlockingReason(current, update));
  }

  [Fact]
  public async Task BuildAndOpen_EmbedsProgramFilesAndExcludesMutableData()
  {
    using var temp = new TemporaryDirectory();
    string source = temp.Combine("source");
    Directory.CreateDirectory(Path.Combine(source, "Resources"));
    Directory.CreateDirectory(Path.Combine(source, "Settings"));
    File.WriteAllText(Path.Combine(source, "AskMkiM.exe"), "new executable");
    File.WriteAllText(Path.Combine(source, "Ask.Engine.dll"), "engine");
    File.WriteAllText(Path.Combine(source, "Resources", "app.db"), "database");
    File.WriteAllText(Path.Combine(source, "Settings", "user.yaml"), "settings");
    WriteBuildManifest(source, "2.0.0", "2.0.0+test");

    string stub = temp.Combine("stub.exe");
    string update = temp.Combine("AskMkiM_Update_2.0.0.exe");
    File.WriteAllText(stub, "stub executable bytes");

    var builder = new UpdatePackageBuilder();
    var manifest = await builder.BuildAsync(source, stub, update);
    using OpenedUpdatePackage package = await UpdatePackageReader.OpenAsync(update);

    Assert.Equal("2.0.0", manifest.Version);
    Assert.Equal("2.0.0+test", package.Manifest.BuildIdentifier);
    Assert.Contains(package.Manifest.Files, file => file.Path == "AskMkiM.exe");
    Assert.Contains(package.Manifest.Files, file => file.Path == "Ask.Engine.dll");
    Assert.DoesNotContain(package.Manifest.Files, file => file.Path == "Resources/app.db");
    Assert.DoesNotContain(package.Manifest.Files, file => file.Path.StartsWith("Settings/"));
  }

  [Fact]
  public async Task Install_UpdatesProgramFilesAndPreservesSettingsAndDatabase()
  {
    using var temp = new TemporaryDirectory();
    string source = temp.Combine("source");
    string target = temp.Combine("target");
    Directory.CreateDirectory(Path.Combine(source, "Resources"));
    Directory.CreateDirectory(Path.Combine(source, "Settings"));
    Directory.CreateDirectory(Path.Combine(target, "Resources"));
    Directory.CreateDirectory(Path.Combine(target, "Settings"));

    File.WriteAllText(Path.Combine(source, "AskMkiM.exe"), "new executable");
    File.WriteAllText(Path.Combine(source, "Ask.Engine.dll"), "new engine");
    File.WriteAllText(Path.Combine(source, "Resources", "app.db"), "new database must be ignored");
    WriteBuildManifest(source, "2.0.0", "2.0.0+new");

    File.WriteAllText(Path.Combine(target, "AskMkiM.exe"), "old executable");
    File.WriteAllText(Path.Combine(target, "Ask.Engine.dll"), "old engine");
    File.WriteAllText(Path.Combine(target, "Resources", "app.db"), "production database");
    File.WriteAllText(Path.Combine(target, "Settings", "delaySettings.yaml"), "production settings");
    WriteBuildManifest(target, "1.0.0", "1.0.0+old");

    string stub = temp.Combine("stub.exe");
    string update = temp.Combine("update.exe");
    File.WriteAllText(stub, "stub");
    await new UpdatePackageBuilder().BuildAsync(source, stub, update);
    using OpenedUpdatePackage package = await UpdatePackageReader.OpenAsync(update);

    UpdateInstallationResult result = await new UpdateInstallationService().InstallAsync(
      package,
      Path.Combine(target, "AskMkiM.exe"));

    Assert.Equal(InstallationMode.Update, result.Mode);
    Assert.NotNull(result.PreviousVersion);
    Assert.NotNull(result.BackupDirectory);
    Assert.Equal("1.0.0", result.PreviousVersion.Version);
    Assert.Equal("new executable", File.ReadAllText(Path.Combine(target, "AskMkiM.exe")));
    Assert.Equal("new engine", File.ReadAllText(Path.Combine(target, "Ask.Engine.dll")));
    Assert.Equal("production database", File.ReadAllText(Path.Combine(target, "Resources", "app.db")));
    Assert.Equal("production settings", File.ReadAllText(Path.Combine(target, "Settings", "delaySettings.yaml")));
    Assert.True(File.Exists(Path.Combine(result.BackupDirectory, "DataSnapshot", "Resources", "app.db")));
    Assert.True(File.Exists(Path.Combine(result.BackupDirectory, "DataSnapshot", "Settings", "delaySettings.yaml")));
  }

  [Fact]
  public async Task Install_RemovesOnlyFilesManagedByPreviousUpdate()
  {
    using var temp = new TemporaryDirectory();
    string firstSource = temp.Combine("source-1");
    string secondSource = temp.Combine("source-2");
    string target = temp.Combine("target");
    Directory.CreateDirectory(firstSource);
    Directory.CreateDirectory(secondSource);
    Directory.CreateDirectory(target);

    PrepareProgram(firstSource, "1.0.0", "first");
    File.WriteAllText(Path.Combine(firstSource, "Obsolete.dll"), "managed obsolete file");
    PrepareProgram(secondSource, "2.0.0", "second");
    PrepareProgram(target, "0.9.0", "installed");
    File.WriteAllText(Path.Combine(target, "UnknownPlugin.dll"), "must stay");

    string stub = temp.Combine("stub.exe");
    File.WriteAllText(stub, "stub");
    await InstallBuiltPackageAsync(temp, firstSource, stub, target, "first-update.exe");
    Assert.True(File.Exists(Path.Combine(target, "Obsolete.dll")));

    await InstallBuiltPackageAsync(temp, secondSource, stub, target, "second-update.exe");

    Assert.False(File.Exists(Path.Combine(target, "Obsolete.dll")));
    Assert.True(File.Exists(Path.Combine(target, "UnknownPlugin.dll")));
  }

  [Fact]
  public async Task Install_RestoresAlreadyReplacedFilesWhenLaterReplacementFails()
  {
    using var temp = new TemporaryDirectory();
    string source = temp.Combine("source");
    string target = temp.Combine("target");
    Directory.CreateDirectory(source);
    Directory.CreateDirectory(target);
    PrepareProgram(source, "2.0.0", "new executable");
    PrepareProgram(target, "1.0.0", "old executable");
    File.WriteAllText(Path.Combine(source, "ZLocked.dll"), "new locked file");
    string lockedTarget = Path.Combine(target, "ZLocked.dll");
    File.WriteAllText(lockedTarget, "old locked file");
    File.SetAttributes(lockedTarget, FileAttributes.ReadOnly);

    string stub = temp.Combine("stub.exe");
    string update = temp.Combine("rollback-update.exe");
    File.WriteAllText(stub, "stub");
    await new UpdatePackageBuilder().BuildAsync(source, stub, update);
    using OpenedUpdatePackage package = await UpdatePackageReader.OpenAsync(update);

    try
    {
      await Assert.ThrowsAsync<UnauthorizedAccessException>(() => new UpdateInstallationService().InstallAsync(
        package,
        Path.Combine(target, "AskMkiM.exe")));
      Assert.Equal("old executable", File.ReadAllText(Path.Combine(target, "AskMkiM.exe")));
    }
    finally
    {
      File.SetAttributes(lockedTarget, FileAttributes.Normal);
    }
  }

  [Fact]
  public async Task Install_StagesOnlyChangedBytesAndKeepsIdenticalFilesInPlace()
  {
    using var temp = new TemporaryDirectory();
    string source = temp.Combine("source"), target = temp.Combine("target"), stub = temp.Combine("stub.exe");
    Directory.CreateDirectory(source);
    Directory.CreateDirectory(target);
    PrepareProgram(source, "2.0.0", "new executable");
    PrepareProgram(target, "1.0.0", "old executable");
    File.WriteAllText(stub, "stub");
    string unchanged = Path.Combine(target, "Unchanged.dll");
    File.WriteAllText(unchanged, "same");
    File.WriteAllText(Path.Combine(source, "Unchanged.dll"), "same");
    var time = new DateTime(2020, 1, 2, 3, 4, 6, DateTimeKind.Utc);
    File.SetLastWriteTimeUtc(unchanged, time);
    string packagePath = temp.Combine("update.exe");
    await new UpdatePackageBuilder().BuildAsync(source, stub, packagePath);
    using OpenedUpdatePackage package = await UpdatePackageReader.OpenAsync(packagePath);

    bool checkedStaging = false;
    var result = await new UpdateInstallationService().InstallAsync(package, Path.Combine(target, "AskMkiM.exe"),
      new InlineProgress(message =>
      {
        if (!message.StartsWith("Создание резервной копии", StringComparison.Ordinal)) return;
        string staging = Assert.Single(Directory.EnumerateDirectories(target, ".update-staging-*"));
        Assert.False(File.Exists(Path.Combine(staging, "Unchanged.dll")));
        Assert.True(File.Exists(Path.Combine(staging, "AskMkiM.exe")));
        checkedStaging = true;
      }));

    Assert.True(checkedStaging);
    Assert.Equal(2, result.ReplacedFiles);
    Assert.Equal(time, File.GetLastWriteTimeUtc(unchanged));
    Assert.NotNull(result.BackupDirectory);
    Assert.False(File.Exists(Path.Combine(result.BackupDirectory, "ProgramFiles", "Unchanged.dll")));
    Assert.Empty(Directory.EnumerateDirectories(target, ".update-staging-*"));
  }

  [Fact]
  public async Task Install_RejectsDamagedPayloadEvenIfInstalledFileMatchesExpectedHash()
  {
    using var temp = new TemporaryDirectory();
    string target = temp.Combine("target"), packagePath = temp.Combine("update.exe");
    Directory.CreateDirectory(target);
    PrepareProgram(target, "1.0.0", "old executable");
    var original = Path.Combine(target, "Unchanged.dll");
    File.WriteAllText(original, "good");
    var manifest = new UpdateManifest
    {
      Version = "2.0.0",
      BuildIdentifier = "2.0.0+test",
      Files = new[] { new UpdateFileEntry("Unchanged.dll", 4, HashService.ComputeSha256(original)) },
    };
    using var zip = new MemoryStream();
    using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
    {
      using (Stream file = archive.CreateEntry("Unchanged.dll").Open()) file.Write("bad!"u8);
      using Stream entry = archive.CreateEntry(".askmkim-update/manifest.json").Open();
      JsonSerializer.Serialize(entry, manifest);
    }
    using (var packageFile = File.Create(packagePath))
    {
      packageFile.Write("previously published EXE layout"u8);
      zip.WriteTo(packageFile);
      packageFile.Write(BitConverter.GetBytes(zip.Length));
      packageFile.Write(Encoding.ASCII.GetBytes("ASKMKIMUPDATEV1!"));
    }

    using OpenedUpdatePackage package = await UpdatePackageReader.OpenAsync(packagePath);
    await Assert.ThrowsAsync<InvalidDataException>(() => new UpdateInstallationService().InstallAsync(
      package, Path.Combine(target, "AskMkiM.exe")));

    Assert.Equal("good", File.ReadAllText(original));
    Assert.Equal("old executable", File.ReadAllText(Path.Combine(target, "AskMkiM.exe")));
    Assert.False(Directory.Exists(Path.Combine(target, "UpdateBackups")));
    Assert.Empty(Directory.EnumerateDirectories(target, ".update-staging-*"));
  }

  [Theory]
  [InlineData(false, false)]
  [InlineData(false, true)]
  [InlineData(true, false)]
  [InlineData(true, true)]
  public async Task Install_FreshInstallsInEmptyOrMissingFolderWithoutCopyingMutableData(bool existing, bool exePath)
  {
    using var temp = new TemporaryDirectory();
    string target = temp.Combine("new", "Bin");
    if (existing) Directory.CreateDirectory(target);
    string path = exePath ? Path.Combine(target, "AskMkiM.exe") : target;
    var resolved = InstallationTarget.Resolve(path);
    Assert.Equal(InstallationMode.FreshInstall, resolved.Mode);
    Assert.Equal(existing, Directory.Exists(target));

    using OpenedUpdatePackage package = await CreateFreshPackageAsync(temp);
    var result = await new UpdateInstallationService().InstallAsync(package, path, expectedMode: InstallationMode.FreshInstall);

    Assert.Equal(InstallationMode.FreshInstall, result.Mode);
    Assert.Null(result.PreviousVersion);
    Assert.Null(result.BackupDirectory);
    Assert.Equal(0, result.RemovedFiles);
    Assert.Equal("new executable", File.ReadAllText(Path.Combine(target, "AskMkiM.exe")));
    Assert.Equal("new engine", File.ReadAllText(Path.Combine(target, "Sub", "Ask.Engine.dll")));
    Assert.True(File.Exists(Path.Combine(target, ".askmkim-installed-manifest.json")));
    Assert.False(Directory.Exists(Path.Combine(target, "UpdateBackups")));
    Assert.False(File.Exists(Path.Combine(target, "Resources", "app.db")));
    Assert.False(Directory.Exists(Path.Combine(target, "Settings")));
    Assert.Empty(Directory.EnumerateDirectories(target, ".update-staging-*"));
    Assert.Equal(InstallationMode.Update, InstallationTarget.Resolve(target).Mode);
    Assert.Equal("2.0.0", InstallationTarget.Resolve(target).CurrentVersion!.Version);
  }

  [Theory]
  [InlineData("")]
  [InlineData("AskMkiM")]
  [InlineData("AskMkiM/Bin")]
  public async Task Install_SelectedParentCreatesCanonicalLayoutAndPreservesOtherFiles(string suffix)
  {
    using var temp = new TemporaryDirectory();
    string parent = temp.Combine("selected");
    Directory.CreateDirectory(parent);
    string unrelated = Path.Combine(parent, "unrelated.txt");
    File.WriteAllText(unrelated, "keep");
    string selection = Path.Combine(parent, suffix);
    string bin = Path.Combine(parent, "AskMkiM", "Bin");
    var target = InstallationTarget.ResolveSelection(selection);
    Assert.Equal(InstallationMode.FreshInstall, target.Mode);
    Assert.Equal(Path.Combine(bin, "AskMkiM.exe"), target.ExecutablePath);
    Assert.False(Directory.Exists(bin));

    using var package = await CreateFreshPackageAsync(temp);
    var result = await new UpdateInstallationService().InstallAsync(package, target.ExecutablePath, expectedMode: target.Mode);
    Assert.Equal(InstallationMode.FreshInstall, result.Mode);
    Assert.Equal("new executable", File.ReadAllText(target.ExecutablePath));
    Assert.Equal("keep", File.ReadAllText(unrelated));
    Assert.False(File.Exists(Path.Combine(parent, "AskMkiM.exe")));
    Assert.Equal(InstallationMode.Update, InstallationTarget.ResolveSelection(selection).Mode);
  }

  [Fact]
  public void ResolveSelection_RecognizesExistingLegacyFolderAndExplicitExecutable()
  {
    using var temp = new TemporaryDirectory();
    string old = temp.Combine("legacy");
    PrepareProgram(old, "1.0.0", "old executable");
    var target = InstallationTarget.ResolveSelection(old);
    Assert.Equal(InstallationMode.Update, target.Mode);
    Assert.Equal(Path.Combine(old, "AskMkiM.exe"), target.ExecutablePath);
    Assert.Equal(target, InstallationTarget.ResolveSelection(target.ExecutablePath));
  }

  [Fact]
  public void ResolveSelection_RefusesOccupiedFinalBin()
  {
    using var temp = new TemporaryDirectory();
    string parent = temp.Combine("parent");
    string bin = Path.Combine(parent, "AskMkiM", "Bin");
    Directory.CreateDirectory(bin);
    string unrelated = Path.Combine(bin, "keep.txt");
    File.WriteAllText(unrelated, "keep");
    Assert.Throws<InvalidOperationException>(() => InstallationTarget.ResolveSelection(parent));
    Assert.Equal("keep", File.ReadAllText(unrelated));
  }

  [Fact]
  public async Task Install_FreshCopyCanBeUpdatedNormallyLater()
  {
    using var temp = new TemporaryDirectory();
    string target = temp.Combine("target");
    var service = new UpdateInstallationService();
    using (OpenedUpdatePackage first = await CreateFreshPackageAsync(temp))
      await service.InstallAsync(first, target);
    Directory.CreateDirectory(Path.Combine(target, "Resources"));
    File.WriteAllText(Path.Combine(target, "Resources", "app.db"), "user database");
    File.WriteAllText(Path.Combine(target, "unrelated.txt"), "keep");

    string source = temp.Combine("next-source");
    PrepareProgram(source, "3.0.0", "updated executable");
    string stub = temp.Combine("stub.exe"), packagePath = temp.Combine("upgrade.exe");
    File.WriteAllText(stub, "stub");
    await new UpdatePackageBuilder().BuildAsync(source, stub, packagePath);
    using var next = await UpdatePackageReader.OpenAsync(packagePath);
    var result = await service.InstallAsync(next, target, expectedMode: InstallationMode.Update);
    Assert.Equal(InstallationMode.Update, result.Mode);
    Assert.Equal("2.0.0", result.PreviousVersion!.Version);
    Assert.NotNull(result.BackupDirectory);
    Assert.Equal("updated executable", File.ReadAllText(Path.Combine(target, "AskMkiM.exe")));
    Assert.False(File.Exists(Path.Combine(target, "Sub", "Ask.Engine.dll")));
    Assert.Equal("user database", File.ReadAllText(Path.Combine(target, "Resources", "app.db")));
    Assert.Equal("keep", File.ReadAllText(Path.Combine(target, "unrelated.txt")));
  }

  [Fact]
  public async Task Install_RejectsNonemptyUnrecognizedFolderWithoutChangingAnyFiles()
  {
    using var temp = new TemporaryDirectory();
    string target = temp.Combine("target");
    Directory.CreateDirectory(target);
    File.WriteAllText(Path.Combine(target, "unrelated.txt"), "keep");
    File.WriteAllText(Path.Combine(target, ".askmkim-installed-manifest.json"), "not an installation");
    using var package = await CreateFreshPackageAsync(temp);

    await Assert.ThrowsAsync<InvalidOperationException>(() =>
      new UpdateInstallationService().InstallAsync(package, target));
    Assert.Equal("keep", File.ReadAllText(Path.Combine(target, "unrelated.txt")));
    Assert.Equal("not an installation", File.ReadAllText(Path.Combine(target, ".askmkim-installed-manifest.json")));
    Assert.Equal(2, Directory.GetFileSystemEntries(target).Length);
  }

  [Fact]
  public async Task Install_RejectsTargetModeChangeBeforeWriting()
  {
    using var temp = new TemporaryDirectory();
    string target = temp.Combine("target");
    PrepareProgram(target, "1.0.0", "old executable");
    using var package = await CreateFreshPackageAsync(temp);
    await Assert.ThrowsAsync<InvalidOperationException>(() => new UpdateInstallationService().InstallAsync(
      package, target, expectedMode: InstallationMode.FreshInstall));
    Assert.Equal("old executable", File.ReadAllText(Path.Combine(target, "AskMkiM.exe")));
    Assert.False(Directory.Exists(Path.Combine(target, "UpdateBackups")));

    string absent = temp.Combine("absent");
    await Assert.ThrowsAsync<InvalidOperationException>(() => new UpdateInstallationService().InstallAsync(
      package, absent, expectedMode: InstallationMode.Update));
    Assert.False(Directory.Exists(absent));
  }

  [Fact]
  public async Task Install_FreshRollsBackJustItsFilesWhenAConflictAppears()
  {
    using var temp = new TemporaryDirectory();
    string target = temp.Combine("target");
    using var package = await CreateFreshPackageAsync(temp);
    var progress = new InlineProgress(message =>
    {
      if (message.StartsWith("Установка программных файлов", StringComparison.Ordinal))
        File.WriteAllText(Path.Combine(target, "ZLast.dll"), "foreign file");
    });

    await Assert.ThrowsAsync<IOException>(() => new UpdateInstallationService().InstallAsync(package, target, progress));
    Assert.Equal("foreign file", File.ReadAllText(Path.Combine(target, "ZLast.dll")));
    Assert.False(File.Exists(Path.Combine(target, "AskMkiM.exe")));
    Assert.False(Directory.Exists(Path.Combine(target, "Sub")));
    Assert.False(File.Exists(Path.Combine(target, ".askmkim-installed-manifest.json")));
    Assert.False(Directory.Exists(Path.Combine(target, "UpdateBackups")));
    Assert.Single(Directory.EnumerateFileSystemEntries(target));
  }

  [Fact]
  public async Task Install_FreshDetectsCorruptPackageWithoutLeavingProgramFiles()
  {
    using var temp = new TemporaryDirectory();
    string target = temp.Combine("target"), packagePath = temp.Combine("corrupt.exe");
    var manifest = new UpdateManifest
    {
      Version = "2.0.0",
      BuildIdentifier = "2.0.0+test",
      Files = new[] { new UpdateFileEntry("AskMkiM.exe", 4,
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData("good"u8))) },
    };
    using var zip = new MemoryStream();
    using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
    {
      using (Stream file = archive.CreateEntry("AskMkiM.exe").Open()) file.Write("bad!"u8);
      using Stream entry = archive.CreateEntry(".askmkim-update/manifest.json").Open();
      JsonSerializer.Serialize(entry, manifest);
    }

    using (var output = File.Create(packagePath))
    {
      output.Write("stub"u8);
      zip.WriteTo(output);
      output.Write(BitConverter.GetBytes(zip.Length));
      output.Write(Encoding.ASCII.GetBytes("ASKMKIMUPDATEV1!"));
    }

    using OpenedUpdatePackage package = await UpdatePackageReader.OpenAsync(packagePath);
    await Assert.ThrowsAsync<InvalidDataException>(() => new UpdateInstallationService().InstallAsync(package, target));
    Assert.Empty(Directory.EnumerateFileSystemEntries(target));
  }

  [Fact]
  public async Task Install_FreshCancelledBeforePromotionLeavesNoProgramFiles()
  {
    using var temp = new TemporaryDirectory();
    string target = temp.Combine("target");
    using var package = await CreateFreshPackageAsync(temp);
    using var cancellation = new CancellationTokenSource();
    var progress = new InlineProgress(message =>
    {
      if (message.StartsWith("Установка программных файлов", StringComparison.Ordinal))
        cancellation.Cancel();
    });
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
      new UpdateInstallationService().InstallAsync(package, target, progress, cancellation.Token));
    Assert.Empty(Directory.EnumerateFileSystemEntries(target));
  }

  private static async Task<OpenedUpdatePackage> CreateFreshPackageAsync(TemporaryDirectory temp)
  {
    string source = temp.Combine("fresh-source");
    PrepareProgram(source, "2.0.0", "new executable");
    Directory.CreateDirectory(Path.Combine(source, "Sub"));
    Directory.CreateDirectory(Path.Combine(source, "Resources"));
    Directory.CreateDirectory(Path.Combine(source, "Settings"));
    File.WriteAllText(Path.Combine(source, "Sub", "Ask.Engine.dll"), "new engine");
    File.WriteAllText(Path.Combine(source, "ZLast.dll"), "new last");
    File.WriteAllText(Path.Combine(source, "Resources", "app.db"), "must not ship");
    File.WriteAllText(Path.Combine(source, "Settings", "private.yaml"), "must not ship");
    string stub = temp.Combine("fresh-stub.exe"), output = temp.Combine("fresh-package.exe");
    File.WriteAllText(stub, "stub");
    await new UpdatePackageBuilder().BuildAsync(source, stub, output);
    return await UpdatePackageReader.OpenAsync(output);
  }

  private sealed class InlineProgress(Action<string> action) : IProgress<string>
  {
    public void Report(string value) => action(value);
  }

  private static async Task InstallBuiltPackageAsync(
    TemporaryDirectory temp,
    string source,
    string stub,
    string target,
    string outputName)
  {
    string update = temp.Combine(outputName);
    await new UpdatePackageBuilder().BuildAsync(source, stub, update);
    using OpenedUpdatePackage package = await UpdatePackageReader.OpenAsync(update);
    await new UpdateInstallationService().InstallAsync(package, Path.Combine(target, "AskMkiM.exe"));
  }

  private static void PrepareProgram(string directory, string version, string executableContents)
  {
    Directory.CreateDirectory(directory);
    File.WriteAllText(Path.Combine(directory, "AskMkiM.exe"), executableContents);
    WriteBuildManifest(directory, version, $"{version}+test");
  }

  private static void WriteBuildManifest(string directory, string version, string buildIdentifier)
  {
    File.WriteAllText(
      Path.Combine(directory, "build-manifest.json"),
      JsonSerializer.Serialize(new { Version = version, BuildIdentifier = buildIdentifier }));
  }
}
