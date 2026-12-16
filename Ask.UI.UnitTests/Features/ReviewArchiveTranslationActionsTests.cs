using System.Windows;
using Ask.UI.Features.Archive.ViewModels;

namespace Ask.UI.UnitTests.Features.Archive;

public sealed class ReviewArchiveTranslationActionsTests
{
  [Theory]
  [InlineData(true, true, true, 0, true)]
  [InlineData(true, true, true, 1, false)]
  [InlineData(true, true, true, null, false)]
  [InlineData(true, true, false, 0, false)]
  [InlineData(true, false, true, 0, false)]
  [InlineData(false, true, true, 0, false)]
  public void TranslationRequiresASelectedReviewFileWithoutErrors(
    bool review, bool selected, bool hasPath, int? errors, bool expected)
  {
    var vm = new ArchiveViewModel();
    vm.UpdateActionButtons("queue", selected ? "program.pk" : null,
      hasPath ? "program.pk" : null, review, false, false, _ => review, errors);

    Assert.Equal(expected ? Visibility.Visible : Visibility.Collapsed, vm.TranslateReviewFileVisibility);
    Assert.Equal(expected, vm.TranslateSelectedReviewFileCommand.CanExecute(null));
    Assert.Equal(selected && !review ? Visibility.Visible : Visibility.Collapsed, vm.RunInExecutorVisibility);
  }

  [Fact]
  public void RecheckCanShowOrHideTranslationWithoutReselectingTheFile()
  {
    var vm = new ArchiveViewModel();
    void Select(int count) => vm.UpdateActionButtons("queue", "program.pkw", "program.pkw",
      true, false, true, _ => true, count);

    Select(2);
    Assert.False(vm.TranslateSelectedReviewFileCommand.CanExecute(null));
    Select(0);
    Assert.True(vm.TranslateSelectedReviewFileCommand.CanExecute(null));
    Select(1);
    Assert.False(vm.TranslateSelectedReviewFileCommand.CanExecute(null));
  }
}
