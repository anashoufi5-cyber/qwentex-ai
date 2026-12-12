using LLama;
using LLama.Common;
using LLama.Native;
using LLama.Sampling;

namespace QwentexMobile;

/// <summary>
/// In-process SmolVLM 500M runner. Android uses LLamaSharp's Android CPU backend;
/// iOS uses the Metal-enabled llama.framework linked into the iOS app.
/// </summary>
public sealed class LocalQwenEngine : IDisposable
{
    private const string SystemPrompt =
        "You are Qwentex, an AI assistant created by Anas. Be friendly, capable, honest, and helpful. " +
        "You run privately on this device. When asked who created you, say Anas created Qwentex " +
        "with development assistance from ChatGPT. You can understand images when one is attached. " +
        "Prefer concise, direct answers unless the user asks for detail.";

    private LLamaWeights? _model;
    private LLamaContext? _context;
    private MtmdWeights? _vision;
    private InteractiveExecutor? _executor;
    private readonly ChatHistory _history = new();
    private readonly List<SafeMtmdEmbed> _ownedEmbeds = new();
    private string _mediaMarker = "<media>";
    private bool _disposed;

    public bool IsLoaded => _executor is not null;

    public async Task LoadAsync(string modelPath, string projectorPath, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (IsLoaded) return;

        var threads = Math.Clamp(Environment.ProcessorCount - 2, 2, 6);
        var isIos = OperatingSystem.IsIOS();

        // iOS native framework is built with GGML_METAL=ON. Offload as many
        // transformer layers as possible to Metal; Android remains CPU-only.
        var parameters = new ModelParams(modelPath)
        {
            ContextSize = 2048,
            BatchSize = 256,
            UBatchSize = 128,
            GpuLayerCount = isIos ? 99 : 0,
            Threads = threads,
            BatchThreads = threads,
            FlashAttention = isIos
        };

        try
        {
            _model = await LLamaWeights.LoadFromFileAsync(parameters, cancellationToken);
            _context = _model.CreateContext(parameters);

            var mtmdParameters = MtmdContextParams.Default();
            mtmdParameters.UseGpu = isIos;
            mtmdParameters.NThreads = threads;
            mtmdParameters.Warmup = true;
            mtmdParameters.BatchMaxTokens = 1024;
            _vision = await MtmdWeights.LoadFromFileAsync(projectorPath, _model, mtmdParameters, cancellationToken);
            if (!_vision.SupportsVision)
                throw new NotSupportedException("The downloaded vision projector did not report image support.");

            _mediaMarker = mtmdParameters.MediaMarker ?? NativeApi.MtmdDefaultMarker() ?? "<media>";
            _executor = new InteractiveExecutor(_context, _vision);
            _history.AddMessage(AuthorRole.System, SystemPrompt);
        }
        catch
        {
            ReleaseLoadedResources();
            throw;
        }
    }

    /// <summary>
    /// Generates a reply and streams partial text through onToken as tokens arrive.
    /// The UI can show the response immediately instead of waiting for full completion.
    /// </summary>
    public async Task<string> GenerateAsync(
        string userText,
        string? imagePath = null,
        Action<string>? onToken = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (_executor is null || _model is null || _vision is null)
            throw new InvalidOperationException("SmolVLM is not loaded yet. Install the model first.");

        var content = string.IsNullOrWhiteSpace(userText)
            ? "Please describe the attached image."
            : userText.Trim();

        foreach (var oldEmbed in _ownedEmbeds) oldEmbed.Dispose();
        _ownedEmbeds.Clear();
        _executor.Embeds.Clear();

        if (!string.IsNullOrWhiteSpace(imagePath))
        {
            var embed = _vision.LoadMedia(imagePath)
                ?? throw new InvalidOperationException("Qwen could not read the selected image.");
            _ownedEmbeds.Add(embed);
            _executor.Embeds.Add(embed);
            content = _mediaMarker + "\n" + content;
        }

        var prompt = BuildChatDelta(_model, _history, content);
        var inference = new InferenceParams
        {
            MaxTokens = 160,
            SamplingPipeline = new DefaultSamplingPipeline { Temperature = 0.60f }
        };

        var answer = new System.Text.StringBuilder();
        await foreach (var token in _executor.InferAsync(prompt, inference))
        {
            cancellationToken.ThrowIfCancellationRequested();
            answer.Append(token);
            onToken?.Invoke(token);
        }

        var reply = answer.ToString().Trim();
        if (string.IsNullOrWhiteSpace(reply))
            reply = "I couldn't generate a response. Please try a shorter prompt or reset the conversation.";

        _history.AddMessage(AuthorRole.Assistant, reply);
        return reply;
    }

    private static string BuildChatDelta(LLamaWeights model, ChatHistory history, string userContent)
    {
        var pastPrompt = FormatChatHistory(model, history, addAssistant: false);
        history.AddMessage(AuthorRole.User, userContent);
        var fullPrompt = FormatChatHistory(model, history, addAssistant: true);
        if (!fullPrompt.StartsWith(pastPrompt, StringComparison.Ordinal)) return fullPrompt;
        var delta = fullPrompt[pastPrompt.Length..];
        if (pastPrompt.Length > 0 && pastPrompt.EndsWith('\n') && (delta.Length == 0 || delta[0] != '\n'))
            delta = "\n" + delta;
        return delta;
    }

    private static string FormatChatHistory(LLamaWeights model, ChatHistory history, bool addAssistant)
    {
        var template = new LLamaTemplate(model.NativeHandle) { AddAssistant = addAssistant };
        foreach (var message in history.Messages)
            template.Add(message.AuthorRole.ToString().ToLowerInvariant(), message.Content);
        return LLamaTemplate.Encoding.GetString(template.Apply());
    }

    private void ReleaseLoadedResources()
    {
        foreach (var embed in _ownedEmbeds) embed.Dispose();
        _ownedEmbeds.Clear();
        _executor = null;
        _vision?.Dispose(); _vision = null;
        _context?.Dispose(); _context = null;
        _model?.Dispose(); _model = null;
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ReleaseLoadedResources();
    }
}
