using System.IO;
using System.Text;
using Ask.UI.Features.Archive.Services;
using Ask.UI.Features.Archive.Views;

namespace Ask.UI.UnitTests.Features.Archive;

public sealed class ReviewedArchivePublisherTests : IDisposable
{
  private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("ask-review-publish-");
  private readonly string _queue;
  private readonly string _package;

  public ReviewedArchivePublisherTests()
  {
    _queue = Directory.CreateDirectory(Path.Combine(_root.FullName, "ConversionReview")).FullName;
    _package = Directory.CreateDirectory(Path.Combine(_queue, "015_review")).FullName;
  }

  [Fact]
  public void PublishCreatesReadableArchiveAndPreservesAllInputs()
  {
    File.WriteAllText(Path.Combine(_package, "notes.txt"), "keep me");
    var published = Publish(Add("a.pk", "First"), Add("b.pkw", "Second"));

    Assert.Equal("015.apkw", Path.GetFileName(published.ArchivePath));
    Assert.Empty(ArchiveDirectoryService.GetReviewDirectories(_queue));
    Assert.Equal("keep me", File.ReadAllText(Path.Combine(published.PreservedSourcesPath, "notes.txt")));
    Assert.True(File.Exists(Path.Combine(published.PreservedSourcesPath, "a.pk")));
    using var reader = new ArchiveOpeningService();
    reader.Open(published.ArchivePath);
    Assert.Empty(reader.IntegrityNotifications);
    Assert.Equal(new[] { "a.opkw", "b.opkw" }, reader.GetFileList());
    Assert.Equal("First", reader.GetFileText("a.opkw"));
    Assert.Equal("Second", reader.GetFileText("b.opkw"));
  }

  [Theory]
  [InlineData(".pk", false)]
  [InlineData(".pkw", true)]
  public void SuccessfulRecheckPublishesOriginalSourceInsteadOfFormattedTranslation(string extension, bool withReviewHeader)
  {
    Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    const string source = "10 ОК ТЕСТ.1175 * ПУБЛИКАЦИЯ\r\n" +
                          "30 РМ C9/1 = 1.5.53\r\n" +
                          "80 ЦУ Проверьте кабель\r\n" +
                          "   Готово?\r\n" +
                          "310 КЦ\r\n";
    var path = Path.Combine(_package, "program" + extension);
    var encoding = extension == ".pk" ? Encoding.GetEncoding(866) : new UTF8Encoding(false);
    File.WriteAllText(path, (withReviewHeader ? "//=======НАЙДЕНО 1 ОШИБОК\r\n\r\n" : "") + source, encoding);
    File.WriteAllText(Path.ChangeExtension(path, ".opkw"), "Старый форматированный результат трансляции");

    var checkedFile = ArchiveControl.CheckReviewFileForPublication(path, checkedText =>
    {
      Assert.Contains("Проверьте кабель", checkedText);
      Assert.DoesNotContain("НАЙДЕНО", checkedText);
      return 0;
    });
    Assert.Equal(0, checkedFile.ErrorCount);

    var published = Publish(checkedFile);
    Assert.Equal(source, File.ReadAllText(Path.Combine(published.PreservedSourcesPath, Path.GetFileName(path)), encoding));
    using var reader = new ArchiveOpeningService();
    reader.Open(published.ArchivePath);
    Assert.Empty(reader.IntegrityNotifications);
    Assert.Equal(source, reader.GetFileText("program.opkw"));
  }

  [Fact]
  public void ActualTranslationErrorsBlockPublication()
  {
    var path = Path.Combine(_package, "translated.pk");
    File.WriteAllText(path, """
      10 ОК ТЕСТ.1193 * ПОВТОРНАЯ ПРОВЕРКА
      80 ЦУ Проверка архива
      310 КЦ
      """, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

    // The test program deliberately omits the required РМ command.
    var checkedFile = ArchiveControl.CheckReviewFileForPublication(path);
    Assert.True(checkedFile.ErrorCount > 0);
    Assert.Throws<InvalidOperationException>(() => Publish(checkedFile));
    AssertNothingPublished();
  }

  [Fact]
  public void ReadFailureWhileBuildingDoesNotLeaveAPartialArchive()
  {
    var a = Add("a.pk", "one");
    var b = Add("b.pk", "two");
    using var locked = File.Open(Path.ChangeExtension(b.SourcePath, ".opkw"),
      FileMode.Open, FileAccess.Read, FileShare.None);

    Assert.ThrowsAny<IOException>(() => Publish(a, b));
    AssertNothingPublished();
  }

  [Fact]
  public void PublishNeverReplacesAnExistingArchiveOrBackup()
  {
    var existing = Path.Combine(_root.FullName, "015.apkw");
    File.WriteAllText(existing, "existing");
    var backup = Directory.CreateDirectory(Path.Combine(_root.FullName,
      ReviewedArchivePublisher.PublishedSourcesDirectoryName, "015_review")).FullName;
    File.WriteAllText(Path.Combine(backup, "existing.pk"), "backup");

    var published = Publish(Add("a.pk", "checked"));

    Assert.Equal("015_1.apkw", Path.GetFileName(published.ArchivePath));
    Assert.Equal("015_review_1", Path.GetFileName(published.PreservedSourcesPath));
    Assert.Equal("existing", File.ReadAllText(existing));
    Assert.Equal("backup", File.ReadAllText(Path.Combine(backup, "existing.pk")));
  }

  [Fact]
  public void EmptyOrFailedReviewCannotPublish()
  {
    Assert.Throws<InvalidOperationException>(() => Publish());
    Assert.Throws<InvalidOperationException>(() => Publish(Add("failure.pk", "unused", 1)));
    AssertNothingPublished();
  }

  [Theory]
  [InlineData("missing-source")]
  [InlineData("missing-output")]
  [InlineData("changed-source")]
  [InlineData("added-source")]
  [InlineData("changed-output")]
  [InlineData("backup-blocked")]
  public void PublishAbortsWithoutRemovingThePackage(string failure)
  {
    var a = Add("a.pk", "one");
    var output = Path.ChangeExtension(a.SourcePath, ".opkw");
    switch (failure)
    {
      case "missing-source": File.Delete(a.SourcePath); break;
      case "missing-output": File.Delete(output); break;
      case "changed-source": File.AppendAllText(a.SourcePath, " changed"); break;
      case "added-source": Add("new.pkw", "new"); break;
      case "changed-output": File.AppendAllText(output, " changed"); break;
      case "backup-blocked":
        File.WriteAllText(Path.Combine(_root.FullName, ReviewedArchivePublisher.PublishedSourcesDirectoryName), "keep");
        break;
    }

    Assert.ThrowsAny<IOException>(() => Publish(a));
    AssertNothingPublished();
  }

  [Fact]
  public void DuplicateOutputNamesAreRejectedBeforeTranslation()
  {
    Assert.Throws<InvalidOperationException>(() => ReviewedArchivePublisher.GetUniqueOutputs(
      [Path.Combine(_package, "same.pk"), Path.Combine(_package, "SAME.pkw")]));
  }

  private ReviewedArchivePublisher.CheckedFile Add(string name, string translation, int errors = 0)
  {
    var path = Path.Combine(_package, name);
    File.WriteAllText(path, "source");
    File.WriteAllText(Path.ChangeExtension(path, ".opkw"), translation);
    return ReviewedArchivePublisher.CaptureResult(path, errors);
  }

  private ReviewedArchivePublisher.Publication Publish(params ReviewedArchivePublisher.CheckedFile[] files) =>
    ReviewedArchivePublisher.Publish(_root.FullName, _queue, _package, files);

  private void AssertNothingPublished()
  {
    Assert.Empty(Directory.GetFiles(_root.FullName, "*.apkw"));
    Assert.True(Directory.Exists(_package));
    Assert.Empty(Directory.GetDirectories(_root.FullName, ".review-publish-*"));
  }

  public void Dispose() => _root.Delete(recursive: true);
}
