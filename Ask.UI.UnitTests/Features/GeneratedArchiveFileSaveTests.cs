using System.IO;
using Ask.UI.Features.Archive.Services;

namespace Ask.UI.UnitTests.Features.Archive;

public sealed class GeneratedArchiveFileSaveTests : IDisposable
{
  private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("ask-archive-replace-");

  [Fact]
  public void NewFileDoesNotRequireConfirmation()
  {
    var path = CreateArchive();
    var result = Save(path, "test.opkw", "новый текст",
      (_, _) => throw new InvalidOperationException("Unexpected confirmation"));

    Assert.Equal(GeneratedArchiveFileSave.Result.Added, result);
    using var reader = Open(path);
    Assert.Equal("новый текст\n", reader.GetFileText("test.opkw"));
  }

  [Fact]
  public void DecliningLeavesOriginalArchiveBytesUntouched()
  {
    var path = CreateArchive();
    Save(path, "test.opkw", "старый текст", (_, _) => false);
    var before = File.ReadAllBytes(path);
    var prompted = false;

    var result = GeneratedArchiveFileSave.Save(path, "TEST.opkw", [["другой текст"]], (file, archive) =>
    {
      Assert.Equal("test.opkw", file);
      Assert.Equal("package.apkw", archive);
      prompted = true;
      return false;
    }, (_, _) => throw new InvalidOperationException("Decline must not publish"));

    Assert.True(prompted);
    Assert.Equal(GeneratedArchiveFileSave.Result.Cancelled, result);
    Assert.Equal(before, File.ReadAllBytes(path));
    Assert.Empty(Directory.GetFiles(_root.FullName, "*.tmp"));
  }

  [Fact]
  public void ConfirmingReplacesOnlyMatchingFileAndKeepsManifestValid()
  {
    var path = CreateArchive();
    Save(path, "test.opkw", "старый текст", (_, _) => false);
    Save(path, "other.opkw", "соседний файл", (_, _) => false);
    var calls = 0;

    var result = Save(path, "TEST.opkw", "новый текст", (_, _) => { calls++; return true; });

    Assert.Equal(GeneratedArchiveFileSave.Result.Replaced, result);
    Assert.Equal(1, calls);
    using var reader = Open(path);
    Assert.Empty(reader.IntegrityNotifications);
    Assert.Equal(new[] { "other.opkw", "test.opkw" }, reader.GetFileList());
    Assert.Equal("новый текст\n", reader.GetFileText("test.opkw"));
    Assert.Equal("соседний файл\n", reader.GetFileText("other.opkw"));
  }

  [Fact]
  public void AConcurrentSaveIsNotOverwrittenAfterConfirmation()
  {
    var path = CreateArchive();
    Save(path, "test.opkw", "старый текст", (_, _) => false);
    Assert.Throws<GeneratedArchiveFileSave.ArchiveChangedException>(() =>
      Save(path, "test.opkw", "не должно сохраниться", (_, _) =>
      {
        Save(path, "parallel.opkw", "параллельное сохранение", (_, _) => false);
        return true;
      }));

    using var reader = Open(path);
    Assert.Equal("старый текст\n", reader.GetFileText("test.opkw"));
    Assert.Equal("параллельное сохранение\n", reader.GetFileText("parallel.opkw"));
    Assert.Empty(Directory.GetFiles(_root.FullName, "*.tmp"));
  }

  private string CreateArchive() => new ArchiveCreationService().CreateInDirectory("package", _root.FullName);

  private static GeneratedArchiveFileSave.Result Save(string path, string file, string content, Func<string, string, bool> confirm) =>
    GeneratedArchiveFileSave.Save(path, file, [[content]], confirm, (_, publish) => publish());

  private static ArchiveOpeningService Open(string path)
  {
    var reader = new ArchiveOpeningService();
    reader.Open(path);
    return reader;
  }

  public void Dispose() => _root.Delete(recursive: true);
}