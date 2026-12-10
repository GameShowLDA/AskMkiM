using System.IO;
using Ask.Core.Shared.Metadata.Enums.RoleEnums;
using Ask.DataBase.Provider.Context;
using Ask.DataBase.Provider.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using UI.Controls.TextEditorControl;

namespace Ask.UI.UnitTests.Controls.TextEditorControl;

public sealed class EditorZoomTests
{
  [Theory]
  [InlineData("20", 20)]
  [InlineData(" 125% ", 125)]
  [InlineData("133.25", 133.25)]
  [InlineData("400", 400)]
  public void AcceptsDirectPercentInput(string text, double expected)
  {
    Assert.True(EditorZoomSettings.TryParse(text, out var percent));
    Assert.Equal(expected, percent);
  }

  [Theory]
  [InlineData("")]
  [InlineData("0")]
  [InlineData("19")]
  [InlineData("401")]
  [InlineData("1e2")]
  [InlineData("100%%")]
  [InlineData("NaN")]
  public void RejectsInvalidPercentInput(string text)
  {
    Assert.False(EditorZoomSettings.TryParse(text, out _));
  }

  [Fact]
  public void WheelKeepsItsOriginalStepAndLimitsWithoutJumpingFromManualZoom()
  {
    Assert.Equal(21, TextEditorUI.StepFontSize(20, true));
    Assert.Equal(19, TextEditorUI.StepFontSize(20, false));
    Assert.Equal(12, TextEditorUI.StepFontSize(12, false));
    Assert.Equal(48, TextEditorUI.StepFontSize(48, true));
    Assert.Equal(5, TextEditorUI.StepFontSize(4, true));
    Assert.Equal(79, TextEditorUI.StepFontSize(80, false));
  }

  [Fact]
  public void LastZoomSurvivesReopeningAndIsIndependentForEachRole()
  {
    var directory = Directory.CreateTempSubdirectory("ask-editor-zoom-");
    var path = Path.Combine(directory.FullName, "app.db");
    try
    {
      using (var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlite($"Data Source={path}").Options))
        context.Database.EnsureCreated();

      var store = new UiLayoutStorage(path);
      var settings = new EditorZoomSettings(store);
      Assert.Equal(100, settings.Read(RoleType.Administrator));
      settings.Save(RoleType.Administrator, 125);
      settings.Save(RoleType.Administrator, 130);
      settings.Save(RoleType.Administrator, double.NaN);
      settings.Save(RoleType.Developer, 50);
      store.Save(EditorZoomSettings.Workspace, RoleType.Root, new UiLayoutData("bad json"u8.ToArray(), null));

      var reopened = new EditorZoomSettings(new UiLayoutStorage(path));
      Assert.Equal(130, reopened.Read(RoleType.Administrator));
      Assert.Equal(50, reopened.Read(RoleType.Developer));
      Assert.Equal(100, reopened.Read(RoleType.Root));
    }
    finally
    {
      SqliteConnection.ClearAllPools();
      directory.Delete(recursive: true);
    }
  }
}
