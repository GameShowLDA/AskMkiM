using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MainWindowProgram;

public partial class RoleLoginWindow
{
  private const string StartupFramesFile = "StartupMkrFrames.zip";
  private const int StartupFrameCount = 87;
  private const int StartupFramesPerSecond = 30;
  // Match the original welcome panel; the left and final right curves lie off-window.
  private const double StartupWipeCornerRadius = 150;
  private static readonly TimeSpan StartupWipeDuration = TimeSpan.FromMilliseconds(600);
  private static readonly TimeSpan StartupDeadline = TimeSpan.FromSeconds(6);
  private TaskCompletionSource? _startupSceneFinished;
  private CancellationTokenSource? _startupPlayback;

  internal bool EnableStartupScene { get; init; }

  internal Task WaitForStartupSceneAsync() => Volatile.Read(ref _startupSceneFinished)?.Task ?? Task.CompletedTask;

  private void StartStartupScene(string message)
  {
    if (!EnableStartupScene || _startupSceneFinished != null)
      return;

    var archive = Path.Combine(AppContext.BaseDirectory, "Resources", "Startup", StartupFramesFile);
    // Older publish tooling can place Content beside the executable.
    if (!File.Exists(archive))
      archive = Path.Combine(AppContext.BaseDirectory, StartupFramesFile);
    if (!File.Exists(archive))
      return;

    var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    Volatile.Write(ref _startupSceneFinished, finished);
    var wipeComplete = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var playback = new CancellationTokenSource(StartupDeadline);
    _startupPlayback = playback;

    StartupSceneStatus.Text = message;
    StartupScene.Visibility = Visibility.Visible;
    LoginPanel.Visibility = Visibility.Visible;
    LoginPanel.IsHitTestVisible = false;
    _loadingStoryboard?.Remove(LoadingPanel);
    LoadingPanel.Visibility = Visibility.Collapsed;

    double width = ActualWidth > 0 ? ActualWidth : Width;
    double height = ActualHeight > 0 ? ActualHeight : Height;
    double radius = StartupWipeCornerRadius;
    StartupSceneClip.RadiusX = radius;
    StartupSceneClip.RadiusY = radius;
    var initialClip = new Rect(-radius, 0, width / 2 + radius, height);
    var finalClip = new Rect(-radius, 0, width + 2 * radius, height);
    StartupSceneClip.Rect = initialClip;
    var wipe = new RectAnimation(initialClip, finalClip, StartupWipeDuration)
    {
      EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
    };
    wipe.Completed += (_, _) =>
    {
      if (!ReferenceEquals(_startupSceneFinished, finished))
        return;
      LoginPanel.Visibility = Visibility.Collapsed;
      wipeComplete.TrySetResult();
    };
    StartupScene.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
    StartupSceneClip.BeginAnimation(RectangleGeometry.RectProperty, wipe);
    _ = RunStartupSceneAsync(archive, wipeComplete.Task, finished, playback);
  }

  private async Task RunStartupSceneAsync(string path, Task wipeComplete, TaskCompletionSource finished,
    CancellationTokenSource playback)
  {
    var token = playback.Token;
    try
    {
      // Decode on a worker, keep at most one frame waiting for presentation.
      await Task.Run(() => PlayStartupFramesAsync(path, wipeComplete, token), token).WaitAsync(token);
    }
    catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or FormatException
      or NotSupportedException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException)
    {
      // Missing/corrupt art never holds up application startup.
      try { await wipeComplete.WaitAsync(token); }
      catch (OperationCanceledException) { }
    }
    catch (OperationCanceledException)
    {
      // Includes the absolute deadline and explicit window/failure cleanup.
    }
    finally
    {
      if (ReferenceEquals(_startupPlayback, playback))
        _startupPlayback = null;
      playback.Dispose();
      finished.TrySetResult();
    }
  }

  private async Task PlayStartupFramesAsync(string path, Task wipeComplete, CancellationToken token)
  {
    using var archive = ZipFile.OpenRead(path);
    if (archive.Entries.Count != StartupFrameCount)
      throw new InvalidDataException("Неполный набор кадров заставки.");
    var frames = Enumerable.Range(0, StartupFrameCount)
      .Select(index => archive.GetEntry($"frame_{index:000}.png")
        ?? throw new InvalidDataException("Неполный набор кадров заставки.")).ToArray();

    await PresentStartupFrameAsync(DecodeStartupFrame(frames[0]), token);
    await wipeComplete.WaitAsync(token);
    var clock = Stopwatch.StartNew();
    for (int index = 1; index < frames.Length; index++)
    {
      var nextTime = TimeSpan.FromSeconds((double)index / StartupFramesPerSecond);
      var delay = nextTime - clock.Elapsed;
      if (delay > TimeSpan.Zero)
        await Task.Delay(delay, token);
      // A slow frame must not queue a backlog of stale images.
      index = Math.Clamp((int)(clock.Elapsed.TotalSeconds * StartupFramesPerSecond), index, frames.Length - 1);
      token.ThrowIfCancellationRequested();
      await PresentStartupFrameAsync(DecodeStartupFrame(frames[index]), token);
    }

    var remaining = TimeSpan.FromSeconds((double)frames.Length / StartupFramesPerSecond) - clock.Elapsed;
    if (remaining > TimeSpan.Zero)
      await Task.Delay(remaining, token);
  }

  private static BitmapSource DecodeStartupFrame(ZipArchiveEntry entry)
  {
    if (entry.Length is <= 0 or > 2_000_000)
      throw new InvalidDataException("Недопустимый кадр заставки.");

    using var bytes = new MemoryStream((int)entry.Length);
    using (var png = entry.Open())
      png.CopyTo(bytes);
    bytes.Position = 0;
    var bitmap = BitmapFrame.Create(bytes, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
    if (bitmap.PixelWidth != 480 || bitmap.PixelHeight != 726)
      throw new InvalidDataException("Неверный размер кадра заставки.");
    bitmap.Freeze();
    return bitmap;
  }

  private Task PresentStartupFrameAsync(BitmapSource frame, CancellationToken token) =>
    Dispatcher.InvokeAsync(() =>
    {
      if (!token.IsCancellationRequested)
        StartupHardware.Source = frame;
    }, DispatcherPriority.Render, token).Task;

  private void ResetStartupScene()
  {
    _startupPlayback?.Cancel();
    Interlocked.Exchange(ref _startupSceneFinished, null)?.TrySetResult();
    StartupScene.BeginAnimation(OpacityProperty, null);
    StartupSceneClip.BeginAnimation(RectangleGeometry.RectProperty, null);
    StartupScene.Visibility = Visibility.Collapsed;
    StartupHardware.Source = null;
    LoginPanel.IsHitTestVisible = true;
  }
}
