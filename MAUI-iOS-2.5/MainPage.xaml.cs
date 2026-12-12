using System.Text;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Media;
using Microsoft.Maui.Storage;

#if ANDROID
using Android.Content;
using Android.OS;
using Android.Speech;
#endif

namespace QwentexMobile;

public partial class MainPage : ContentPage
{
    private readonly QwenModelManager _modelManager = new();
    private readonly LocalQwenEngine _engine = new();
    private string? _pendingImagePath;
    private string? _pendingImageBase64;
    private string? _lastAssistantReply;
    private bool _isSending;
    private bool _isInstalling;
    private bool _startupChecked;

#if ANDROID
    private SpeechRecognizer? _speechRecognizer;
#endif

    public MainPage()
    {
        InitializeComponent();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_startupChecked)
            return;
        _startupChecked = true;
        await CheckModelOnStartupAsync();
    }

    private async Task CheckModelOnStartupAsync()
    {
        if (!_modelManager.IsInstalled)
        {
            ModelSetupCard.IsVisible = true;
            InstallModelButton.IsEnabled = true;
            ConnectionStatus.Text = "ON-DEVICE AI · NOT INSTALLED";
            ModelSetupStatus.Text = "SmolVLM 500M is not installed yet. Tap Download SmolVLM 500M once. The app will download the model and vision file into its private storage.";
            ModelProgressText.Text = "About 546 MB · Wi-Fi recommended · downloads can resume";
            return;
        }

        ModelSetupCard.IsVisible = true;
        InstallModelButton.IsVisible = false;
        ModelSetupStatus.Text = "SmolVLM files found. Loading the on-device AI engine…";
        ModelProgressText.Text = "First load may take a little while on your phone.";
        await LoadEngineAsync();
    }

    private async void OnEntryCompleted(object? sender, EventArgs e) => await SendMessageAsync();
    private async void OnSendClicked(object? sender, EventArgs e) => await SendMessageAsync();

    private async void OnInstallModelClicked(object? sender, EventArgs e)
    {
        if (_isInstalling)
            return;

        var alreadyInstalled = _modelManager.IsInstalled;
        var confirmed = await DisplayAlert(
            alreadyInstalled ? "Load SmolVLM again?" : "Install SmolVLM 500M?",
            alreadyInstalled
                ? "The SmolVLM files are already saved on this phone. Qwentex will try to load them again without downloading them."
                : "Qwentex will download approximately 546 MB from the official GGUF model repository. This is a one-time download. After it finishes, Qwentex runs on this phone without a PC, Ollama, Termux, or an internet connection.",
            alreadyInstalled ? "Load SmolVLM" : "Download model", "Not now");
        if (!confirmed)
            return;

        _isInstalling = true;
        DeviceDisplay.KeepScreenOn = true;
        InstallModelButton.IsEnabled = false;
        InstallModelButton.Text = "Downloading…";
        ModelInstallProgress.Progress = 0;
        ModelSetupStatus.Text = "Downloading SmolVLM model files. Keep Qwentex open and use Wi-Fi if possible. If the download is interrupted, tap Download SmolVLM 500M again to resume.";
        ConnectionStatus.Text = "SMOLVLM · DOWNLOADING MODEL";

        var progress = new Progress<ModelDownloadProgress>(p =>
        {
            const double modelEstimate = 0.437;
            const double projectorEstimate = 0.109;
            var fileEstimate = p.FileNumber == 1 ? modelEstimate : projectorEstimate;
            var fileFraction = p.TotalBytes is > 0
                ? Math.Clamp((double)p.BytesReceived / p.TotalBytes.Value, 0, 1)
                : 0;
            var completedBefore = p.FileNumber == 1 ? 0 : modelEstimate;
            var overall = (completedBefore + fileEstimate * fileFraction) / (modelEstimate + projectorEstimate);
            ModelInstallProgress.Progress = Math.Clamp(overall, 0, 1);
            var percent = p.TotalBytes is > 0 ? $"{fileFraction:P0}" : "downloading";
            ModelProgressText.Text = $"File {p.FileNumber}/2 · {percent} · {FormatBytes(p.BytesReceived)}";
        });

        try
        {
            if (!alreadyInstalled)
            {
                await _modelManager.InstallAsync(progress);
                ModelInstallProgress.Progress = 1;
            }
            ModelSetupStatus.Text = "Model files ready. Loading SmolVLM into memory…";
            ModelProgressText.Text = "This phone is preparing the on-device AI.";
            await LoadEngineAsync();
        }
        catch (Exception ex)
        {
            InstallModelButton.IsVisible = true;
            InstallModelButton.IsEnabled = true;
            InstallModelButton.Text = "Resume / retry";
            ModelSetupStatus.Text = "The model could not be fully installed. Your partial download has been kept where possible. Check your connection and tap Resume / retry.";
            ModelProgressText.Text = ex.Message.Length > 110 ? ex.Message[..110] + "…" : ex.Message;
            ConnectionStatus.Text = "SMOLVLM · INSTALL INCOMPLETE";
            await DisplayAlert("SmolVLM installation", ex.Message, "OK");
        }
        finally
        {
            DeviceDisplay.KeepScreenOn = false;
            _isInstalling = false;
        }
    }

    private async Task LoadEngineAsync()
    {
        try
        {
            InstallModelButton.IsVisible = false;
            InstallModelButton.IsEnabled = false;
            ModelSetupCard.IsVisible = true;
            ModelSetupStatus.Text = "Loading SmolVLM 500M and its vision encoder into phone memory…";
            ModelProgressText.Text = "CPU inference · context size 2048";
            ConnectionStatus.Text = "SMOLVLM · LOADING";
            await _engine.LoadAsync(_modelManager.ModelPath, _modelManager.ProjectorPath);
            ModelSetupCard.IsVisible = false;
            ConnectionStatus.Text = "SMOLVLM · ON THIS PHONE";
            AddMessageBubble("QWENTEX", "SmolVLM 500M is ready. I'm running directly on this phone. You can now chat or attach an image, even without internet.", false);
        }
        catch (OutOfMemoryException)
        {
            InstallModelButton.IsVisible = true;
            InstallModelButton.IsEnabled = true;
            InstallModelButton.Text = "Retry loading";
            ModelSetupStatus.Text = "The model files are installed, but this phone ran out of memory while loading SmolVLM. Close other apps and try again. SmolVLM 500M may need a phone with more available RAM.";
            ModelProgressText.Text = "Model files are kept on this phone; they do not need to be downloaded again.";
            ConnectionStatus.Text = "SMOLVLM · NOT ENOUGH MEMORY";
            await DisplayAlert("Not enough memory", "SmolVLM 500M could not fit into the phone's available memory. Close other apps and restart Qwentex. A phone with more RAM may be required.", "OK");
        }
        catch (Exception ex)
        {
            InstallModelButton.IsVisible = true;
            InstallModelButton.IsEnabled = true;
            InstallModelButton.Text = "Retry loading";
            ModelSetupStatus.Text = "The SmolVLM files are present, but the local AI engine could not start. The files are kept; see the error for details.";
            ModelProgressText.Text = ex.Message.Length > 110 ? ex.Message[..110] + "…" : ex.Message;
            ConnectionStatus.Text = "SMOLVLM · LOAD ERROR";
            await DisplayAlert("SmolVLM startup error", ex.Message, "OK");
        }
    }

    private async Task SendMessageAsync()
    {
        if (_isSending)
            return;
        if (!_engine.IsLoaded)
        {
            await DisplayAlert("Download SmolVLM 500M first", "Tap Download SmolVLM 500M above to download and set up the on-device AI model.", "OK");
            return;
        }

        var text = MessageEntry.Text?.Trim() ?? string.Empty;
        var imagePath = _pendingImagePath;
        var imagePreview = _pendingImageBase64;
        if (string.IsNullOrWhiteSpace(text) && imagePath is null)
            return;

        _isSending = true;
        MessageEntry.Text = string.Empty;
        _pendingImagePath = null;
        _pendingImageBase64 = null;
        AttachmentNotice.IsVisible = false;
        var userText = string.IsNullOrWhiteSpace(text) ? "What is in this image?" : text;
        AddMessageBubble("YOU", userText, true, imagePreview);
        ConnectionStatus.Text = "SMOLVLM · THINKING";

        var thinking = new Label
        {
            Text = "Qwentex is thinking on this phone…",
            TextColor = Color.FromArgb("#9AA6C4"),
            FontSize = 12,
            Margin = new Thickness(6, 0)
        };
        MessagesStack.Children.Add(thinking);
        await ChatScroll.ScrollToAsync(thinking, ScrollToPosition.End, true);

        try
        {
            var streamed = new StringBuilder();
            var reply = await _engine.GenerateAsync(userText, imagePath, token =>
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    streamed.Append(token);
                    thinking.Text = streamed.ToString();
                });
            });
            MessagesStack.Children.Remove(thinking);
            _lastAssistantReply = reply;
            AddMessageBubble("QWENTEX", reply, false);
            ConnectionStatus.Text = "SMOLVLM · ON THIS PHONE";
        }
        catch (Exception ex)
        {
            MessagesStack.Children.Remove(thinking);
            AddMessageBubble("LOCAL AI ERROR", ex.Message, false);
            ConnectionStatus.Text = "SMOLVLM · ERROR";
        }
        finally
        {
            if (!string.IsNullOrWhiteSpace(imagePath))
            {
                try { File.Delete(imagePath); } catch { /* Temporary cache cleanup is best-effort. */ }
            }
            _isSending = false;
            MessageEntry.Focus();
        }
    }

    private void AddMessageBubble(string speaker, string message, bool isUser, string? imageBase64 = null)
    {
        var content = new VerticalStackLayout { Spacing = 7 };
        content.Children.Add(new Label
        {
            Text = speaker,
            FontSize = 9,
            CharacterSpacing = 1.2,
            FontAttributes = FontAttributes.Bold,
            TextColor = isUser ? Color.FromArgb("#E4DCFF") : Color.FromArgb("#B6A5FF")
        });

        if (!string.IsNullOrWhiteSpace(imageBase64))
        {
            try
            {
                var bytes = Convert.FromBase64String(imageBase64);
                content.Children.Add(new Image
                {
                    Source = ImageSource.FromStream(() => new MemoryStream(bytes)),
                    HeightRequest = 150,
                    Aspect = Aspect.AspectFit
                });
            }
            catch { /* Keep the text bubble even if the preview cannot be decoded. */ }
        }

        content.Children.Add(new Label
        {
            Text = message,
            FontSize = 14,
            TextColor = Color.FromArgb("#F5F6FF"),
            LineBreakMode = LineBreakMode.WordWrap
        });

        var bubble = new Border
        {
            Content = content,
            Padding = new Thickness(14, 11),
            StrokeThickness = 1,
            Stroke = isUser ? Color.FromArgb("#7560CE") : Color.FromArgb("#29375A"),
            BackgroundColor = isUser ? Color.FromArgb("#5945A9") : Color.FromArgb("#192440"),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = new CornerRadius(18) },
            HorizontalOptions = isUser ? LayoutOptions.End : LayoutOptions.Start,
            MaximumWidthRequest = 340
        };
        MessagesStack.Children.Add(bubble);
        MainThread.BeginInvokeOnMainThread(async () => await ChatScroll.ScrollToAsync(bubble, ScrollToPosition.End, true));
    }

    private async void OnPickImageClicked(object? sender, EventArgs e)
    {
        try
        {
            var photo = await MediaPicker.Default.PickPhotoAsync();
            if (photo is null)
                return;

            await using var stream = await photo.OpenReadAsync();
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory);
            if (memory.Length > 12 * 1024 * 1024)
            {
                await DisplayAlert("Image too large", "Please choose an image smaller than 12 MB.", "OK");
                return;
            }

            var imageBytes = memory.ToArray();
            _pendingImageBase64 = Convert.ToBase64String(imageBytes);
            _pendingImagePath = Path.Combine(FileSystem.CacheDirectory, $"qwentex-image-{Guid.NewGuid():N}{Path.GetExtension(photo.FileName)}");
            await File.WriteAllBytesAsync(_pendingImagePath, imageBytes);
            AttachmentText.Text = $"Image attached: {photo.FileName}";
            AttachmentNotice.IsVisible = true;
        }
        catch (Exception ex)
        {
            await DisplayAlert("Image error", ex.Message, "OK");
        }
    }

    private void OnRemoveImageClicked(object? sender, EventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_pendingImagePath))
        {
            try { File.Delete(_pendingImagePath); } catch { }
        }
        _pendingImagePath = null;
        _pendingImageBase64 = null;
        AttachmentNotice.IsVisible = false;
    }

    private async void OnSettingsClicked(object? sender, EventArgs e)
    {
        var details = _modelManager.IsInstalled
            ? "SmolVLM 500M is stored in this app's private storage. Chat and image understanding run locally on this device. No Ollama server, Termux, PC, or LAN connection is used."
            : "Qwentex uses SmolVLM 500M locally. Tap Download SmolVLM 500M to download the model and vision projector once (about 546 MB). After setup, the app can run offline.";
        await DisplayAlert("Qwentex · On-device AI", details, "Close");
    }

    private async void OnSpeakClicked(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_lastAssistantReply))
        {
            await DisplayAlert("Voice", "Qwentex has not replied yet. Send a message first.", "OK");
            return;
        }
        try
        {
            await TextToSpeech.Default.SpeakAsync(_lastAssistantReply);
        }
        catch (Exception ex)
        {
            await DisplayAlert("Voice error", ex.Message, "OK");
        }
    }

    private async void OnVoiceClicked(object? sender, EventArgs e)
    {
#if ANDROID
        try
        {
            var permission = await Permissions.RequestAsync<Permissions.Microphone>();
            if (permission != PermissionStatus.Granted)
            {
                await DisplayAlert("Microphone permission", "Allow microphone access to use voice input.", "OK");
                return;
            }
            _speechRecognizer?.Destroy();
            _speechRecognizer = SpeechRecognizer.CreateSpeechRecognizer(Platform.CurrentActivity!);
            _speechRecognizer.SetRecognitionListener(new QwentexRecognitionListener(
                recognized => MainThread.BeginInvokeOnMainThread(() =>
                {
                    MessageEntry.Text = recognized;
                    MessageEntry.Focus();
                }),
                error => MainThread.BeginInvokeOnMainThread(async () => await DisplayAlert("Voice input", error, "OK"))));
            var intent = new Intent(RecognizerIntent.ActionRecognizeSpeech);
            intent.PutExtra(RecognizerIntent.ExtraLanguageModel, RecognizerIntent.LanguageModelFreeForm);
            intent.PutExtra(RecognizerIntent.ExtraLanguage, Java.Util.Locale.Default.ToLanguageTag());
            intent.PutExtra(RecognizerIntent.ExtraPrompt, "Speak to Qwentex");
            _speechRecognizer.StartListening(intent);
        }
        catch (Exception ex)
        {
            await DisplayAlert("Voice input unavailable", ex.Message, "OK");
        }
#else
        await DisplayAlert("Voice input", "Voice input is not enabled in this iOS build yet.", "OK");
#endif
    }

    private static string FormatBytes(long bytes)
    {
        const double gib = 1024d * 1024d * 1024d;
        const double mib = 1024d * 1024d;
        return bytes >= gib ? $"{bytes / gib:F2} GB" : $"{bytes / mib:F0} MB";
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        // Keep the model loaded while the app is backgrounded; it will be disposed by process shutdown.
    }
}

#if ANDROID
internal sealed class QwentexRecognitionListener : Java.Lang.Object, IRecognitionListener
{
    private readonly Action<string> _onText;
    private readonly Action<string> _onError;

    public QwentexRecognitionListener(Action<string> onText, Action<string> onError)
    {
        _onText = onText;
        _onError = onError;
    }

    public void OnBeginningOfSpeech() { }
    public void OnBufferReceived(byte[]? buffer) { }
    public void OnEndOfSpeech() { }
    public void OnEvent(int eventType, Bundle? parameters) { }
    public void OnPartialResults(Bundle? partialResults) { }
    public void OnReadyForSpeech(Bundle? parameters) { }
    public void OnRmsChanged(float rmsdB) { }

    public void OnError(SpeechRecognizerError error) => _onError($"Speech recognition error: {error}");

    public void OnResults(Bundle? results)
    {
        var matches = results?.GetStringArrayList(SpeechRecognizer.ResultsRecognition);
        var recognized = matches?.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(recognized))
            _onError("I couldn't hear any words. Please try again.");
        else
            _onText(recognized);
    }
}
#endif
