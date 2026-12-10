using System.IO;
using System.Windows;
using System.Windows.Controls;
using Ask.Core.Shared.Metadata.Enums.RoleEnums;
using Ask.DataBase.Provider.Context;
using Ask.DataBase.Provider.Services;
using Ask.UI.Features.Archive.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Ask.UI.UnitTests.Features.Archive;

public sealed class ArchivePreviewLayoutTests
{
  [Fact]
  public void SavedSplitIsRestoredByAnotherViewAndKeptSeparateForEachRole()
  {
    using var fixture = new Database();
    var store = new UiLayoutStorage(fixture.Path);
    store.Save("runner", RoleType.Administrator, new UiLayoutData([1], [2]));
    var first = new ArchivePreviewLayout(store);
    Assert.Equal(0.5, first.Read(RoleType.Administrator));
    first.Save(RoleType.Administrator, 0.3);
    first.Save(RoleType.Developer, 0.65);

    var reopened = new ArchivePreviewLayout(new UiLayoutStorage(fixture.Path));
    Assert.Equal(0.3, reopened.Read(RoleType.Administrator));
    Assert.Equal(0.65, reopened.Read(RoleType.Developer));
    Assert.Equal(0.5, reopened.Read(RoleType.Root));
    Assert.Equal(new byte[] { 1 }, store.Read("runner", RoleType.Administrator)?.LayoutJson);
  }

  [Fact]
  public void InvalidOrMissingSplitFallsBackToEqualPanels()
  {
    using var fixture = new Database();
    var store = new UiLayoutStorage(fixture.Path);
    var layout = new ArchivePreviewLayout(store);
    store.Save(ArchivePreviewLayout.Workspace, RoleType.Administrator, new UiLayoutData("not json"u8.ToArray(), null));
    store.Save(ArchivePreviewLayout.Workspace, RoleType.Developer, new UiLayoutData("""{"FilesShare":1}"""u8.ToArray(), null));
    Assert.Equal(0.5, layout.Read(RoleType.Administrator));
    Assert.Equal(0.5, layout.Read(RoleType.Developer));

    layout.Save(RoleType.Administrator, 0.28);
    layout.Save(RoleType.Administrator, double.NaN);
    Assert.Equal(0.28, layout.Read(RoleType.Administrator));
  }

  [Fact]
  public void SplitUsesProportionalRowsAndIgnoresHiddenPreview()
  {
    var files = new RowDefinition { Height = new GridLength(210, GridUnitType.Star) };
    var editor = new RowDefinition { Height = new GridLength(490, GridUnitType.Star) };
    Assert.Equal(0.3, ArchivePreviewLayout.GetFilesShare(files, editor)!.Value, 10);
    editor.Height = new GridLength(0);
    Assert.Null(ArchivePreviewLayout.GetFilesShare(files, editor));
    ArchivePreviewLayout.Apply(files, editor, 0.3);
    Assert.True(files.Height.IsStar);
    Assert.True(editor.Height.IsStar);
    Assert.Equal(0.3, files.Height.Value, 10);
    Assert.Equal(0.7, editor.Height.Value, 10);
  }

  private sealed class Database : IDisposable
  {
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("ask-archive-preview-");
    internal string Path => System.IO.Path.Combine(_directory.FullName, "app.db");

    internal Database()
    {
      using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlite($"Data Source={Path}").Options);
      context.Database.EnsureCreated();
    }

    public void Dispose()
    {
      SqliteConnection.ClearAllPools();
      _directory.Delete(recursive: true);
    }
  }
}