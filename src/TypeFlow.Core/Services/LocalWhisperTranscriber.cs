using System.Text;
using System.Text.RegularExpressions;
using TypeFlow.Core.Models;
using Whisper.net;

namespace TypeFlow.Core.Services;

public sealed class LocalWhisperTranscriber : ISpeechTranscriber, IDisposable
{
    private readonly WhisperModelManager _modelManager;
    private readonly SemaphoreSlim _loadGate = new(1, 1);

    private WhisperFactory? _factory;
    private string? _loadedModelPath;
    private Timer? _idleTimer;
    private int _idleGeneration;
    private volatile bool _disposed;

    public string EngineName => "Local Whisper";

    public LocalWhisperTranscriber(WhisperModelManager modelManager)
    {
        _modelManager = modelManager;
    }

    /// <summary>
    /// Pre-loads the offline Whisper model while recording starts so cold disk load
    /// overlaps with speech and release-to-paste feels instant.
    /// </summary>
    public async Task PrewarmAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        if (_disposed || cancellationToken.IsCancellationRequested)
        {
            return;
        }

        string? activeModelId = _modelManager.ResolveActiveModelId(settings, out _);
        if (activeModelId is null)
        {
            return;
        }

        string modelPath = _modelManager.GetModelFilePath(activeModelId);
        if (!File.Exists(modelPath))
        {
            return;
        }

        try
        {
            await _loadGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (_disposed) return;
                CancelIdleTimerLocked();
                EnsureFactoryLoadedLocked(modelPath);
                int warmSeconds = settings.LocalModelIdleUnloadSeconds <= 0
                    ? 45
                    : settings.LocalModelIdleUnloadSeconds;
                ScheduleIdleUnloadLocked(warmSeconds);
            }
            finally
            {
                _loadGate.Release();
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }

    public async Task<TranscriptionResult> TranscribeAsync(
        byte[] pcm16Bytes,
        AppSettings settings,
        string? promptHint,
        CancellationToken cancellationToken = default)
    {
        string? activeModelId = _modelManager.ResolveActiveModelId(settings, out string? resolveError);
        if (activeModelId is null)
        {
            return new TranscriptionResult(false, string.Empty, resolveError, EngineName);
        }

        string modelPath = _modelManager.GetModelFilePath(activeModelId);
        int threads = ResolveOptimalThreads(settings);
        float[] samples = WavEncoder.Pcm16BytesToNormalizedFloats(pcm16Bytes);

        await _loadGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            CancelIdleTimerLocked();
            EnsureFactoryLoadedLocked(modelPath);

            var builder = _factory!.CreateBuilder()
                .WithThreads(threads)
                .WithNoContext()
                .WithPrintTimestamps(false)
                .WithTemperature(0f)
                .WithTemperatureInc(0f);

            if (settings.LowEndPcMode)
            {
                builder.WithGreedySamplingStrategy(g => g.WithBestOf(1));
                if (ComputeAudioContextSize(samples.Length) is int audioCtx)
                {
                    builder.WithAudioContextSize(audioCtx);
                }
            }
            else
            {
                builder.WithBeamSearchSamplingStrategy(b => b.WithBeamSize(3));
            }

            var (apiLang, effectivePrompt) = AppSettings.ResolveWhisperLanguageAndPrompt(settings, promptHint);
            if (!string.IsNullOrWhiteSpace(effectivePrompt))
            {
                builder.WithPrompt(effectivePrompt);
            }

            if (string.IsNullOrWhiteSpace(apiLang))
                builder.WithLanguageDetection();
            else
                builder.WithLanguage(apiLang);

            LocalPassOutcome chosen;
            string? alternateText = null;

            await using (var processor = builder.Build())
            {
                if (AppSettings.IsHinglishMode(settings.Language ?? "hinglish-en"))
                {
                    // Whisper's language token applies to the whole decoder window. Rank only
                    // the two requested languages using the same initial 30 s it was trained on.
                    int sampleCount = Math.Min(samples.Length, 30 * WavEncoder.TargetSampleRate);
                    var detection = await Task.Run(() => processor.DetectLanguageWithProbability(
                        samples.AsSpan(0, sampleCount), "en", "hi"), cancellationToken).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (detection.language is not ("en" or "hi"))
                    {
                        throw new InvalidOperationException("Could not identify English or Hindi in this recording.");
                    }

                    var first = await DecodePassAsync(processor, samples, detection.language, settings, cancellationToken).ConfigureAwait(false);
                    chosen = first;

                    if (ShouldTryAlternateHinglishPass(first, detection.language, detection.probability, settings.Dictionary))
                    {
                        string altLang = detection.language == "en" ? "hi" : "en";
                        var second = await DecodePassAsync(processor, samples, altLang, settings, cancellationToken).ConfigureAwait(false);
                        chosen = SelectBetterHinglishPass(first, second, detection.language, settings.Dictionary, out alternateText);
                    }
                }
                else
                {
                    chosen = await DecodePassAsync(processor, samples, apiLang, settings, cancellationToken).ConfigureAwait(false);

                    if (string.Equals(settings.Language?.Trim(), "auto", StringComparison.OrdinalIgnoreCase) &&
                        NeedsAutoEnglishRescue(chosen, settings.Dictionary))
                    {
                        var enPass = await DecodePassAsync(processor, samples, "en", settings, cancellationToken).ConfigureAwait(false);
                        if (IsCleanerEnglishPass(enPass, chosen, settings.Dictionary))
                        {
                            chosen = enPass;
                        }
                    }
                }
            }

            ScheduleIdleUnloadLocked(settings.LowEndPcMode ? 0 : settings.LocalModelIdleUnloadSeconds);
            if (chosen.Uncertain)
            {
                return new TranscriptionResult(false, string.Empty, "Could not recognize the words clearly. Please dictate again.", EngineName);
            }

            string text = chosen.Text.Trim();
            return new TranscriptionResult(
                true,
                text.Any(char.IsLetterOrDigit) ? text : string.Empty,
                null,
                $"Local ({activeModelId})",
                alternateText);
        }
        catch (OperationCanceledException)
        {
            UnloadLocked();
            return new TranscriptionResult(false, string.Empty, "Local transcription cancelled.", EngineName);
        }
        catch (Exception ex)
        {
            UnloadLocked();
            return new TranscriptionResult(false, string.Empty, $"Local Whisper failed: {ex.Message}", EngineName);
        }
        finally
        {
            _loadGate.Release();
        }
    }

    internal sealed record LocalPassOutcome(
        string Language,
        string Text,
        double AvgLogProb,
        bool Uncertain,
        bool HasUncertainEnglishWords,
        string DetectedSegmentLanguage);

    private static async Task<LocalPassOutcome> DecodePassAsync(
        WhisperProcessor processor,
        float[] samples,
        string? languageCode,
        AppSettings settings,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(languageCode))
        {
            processor.ChangeLanguage(languageCode);
        }

        var sb = new StringBuilder();
        var logProbs = new List<double>();
        bool uncertain = false;
        bool hasUncertainEnglish = false;
        string detectedLang = languageCode ?? string.Empty;

        await foreach (var segment in processor.ProcessAsync(samples, cancellationToken).ConfigureAwait(false))
        {
            if (string.IsNullOrEmpty(detectedLang) && !string.IsNullOrEmpty(segment.Language))
            {
                detectedLang = segment.Language;
            }

            double segLogProb = ComputeSegmentAverageLogProb(segment);
            if (IsLowConfidence(segment))
            {
                if (segment.NoSpeechProbability <= 0.6f)
                {
                    uncertain = true;
                    if (double.IsFinite(segLogProb)) logProbs.Add(segLogProb);
                }
                continue;
            }

            if (double.IsFinite(segLogProb)) logProbs.Add(segLogProb);

            string effectiveSegLang = string.IsNullOrEmpty(segment.Language) ? detectedLang : segment.Language;
            if (effectiveSegLang == "en")
            {
                string suspect = FindUncertainEnglishWords(segment.Tokens, settings.Dictionary);
                if (suspect.Length > 0 && WindowsEnglishSpelling.ContainsMisspelling(suspect))
                {
                    var report = RealWordValidator.AnalyzeTranscript(suspect, "en", settings.Dictionary);
                    if (report.UnrecognizedWords > 0 && report.RepairableWords == 0)
                    {
                        hasUncertainEnglish = true;
                        uncertain = true;
                    }
                }
            }

            sb.Append(segment.Text);
        }

        string text = sb.ToString().Trim();
        double avgLogProb = logProbs.Count == 0 ? double.NegativeInfinity : logProbs.Average();
        return new LocalPassOutcome(
            languageCode ?? detectedLang,
            text,
            avgLogProb,
            uncertain,
            hasUncertainEnglish,
            detectedLang);
    }

    internal static bool ShouldTryAlternateHinglishPass(
        LocalPassOutcome first,
        string firstLanguage,
        float detectionProbability,
        IReadOnlyList<DictionaryEntry> dictionary)
    {
        if (first.Uncertain || string.IsNullOrWhiteSpace(first.Text) || detectionProbability < 0.85f)
        {
            return true;
        }

        if (firstLanguage == "hi" || HinglishTransliterator.ContainsDevanagari(first.Text))
        {
            var deva = HinglishTransliterator.AnalyzeDevanagari(first.Text);
            return deva.EnglishLoanwords > 0 || deva.UnattestedWords > 0 || first.AvgLogProb < -0.45;
        }

        var report = RealWordValidator.AnalyzeTranscript(first.Text, "hinglish-en", dictionary);
        return RealWordValidator.ContainsHinglishCue(first.Text) ||
               report.NonRealWords > 0 ||
               first.AvgLogProb < -0.60;
    }

    internal static LocalPassOutcome SelectBetterHinglishPass(
        LocalPassOutcome first,
        LocalPassOutcome second,
        string firstLanguage,
        IReadOnlyList<DictionaryEntry> dictionary,
        out string? alternateText)
    {
        alternateText = null;
        if (second.Uncertain || string.IsNullOrWhiteSpace(second.Text)) return first;
        if (first.Uncertain || string.IsNullOrWhiteSpace(first.Text)) return second;

        var hiPass = firstLanguage == "hi" ? first : second;
        var enPass = firstLanguage == "en" ? first : second;

        var deva = HinglishTransliterator.AnalyzeDevanagari(hiPass.Text);
        var enReport = RealWordValidator.AnalyzeTranscript(enPass.Text, "en", dictionary);
        string hiRoman = HinglishTransliterator.ToRomanHinglish(hiPass.Text);

        // If Hindi pass has no (or at most one stray) strictly-Hindi words and mostly Devanagari-spelled English words while English pass is clean real English, choose English.
        bool noOrStrayStrictHindi = deva.StrictHindiWords == 0 ||
                                    deva.EnglishLoanwords >= Math.Max(3, deva.StrictHindiWords * 4);
        bool hiIsActuallyEnglish = deva.EnglishLoanwords >= 2 &&
                                   noOrStrayStrictHindi &&
                                   deva.EnglishLoanwords >= deva.NativeHindiWords &&
                                   !RealWordValidator.ContainsHinglishCue(enPass.Text) &&
                                   enReport.TotalProseWords > 0 &&
                                   enReport.NonRealWords == 0 &&
                                   enReport.ValidWordRatio >= 0.85 &&
                                   enPass.AvgLogProb >= hiPass.AvgLogProb - 0.15;
        bool hiUnattestedIsEnglish = deva.NativeHindiWords == 0 &&
                                     (deva.EnglishLoanwords > 0 || deva.UnattestedWords > 0) &&
                                     enReport.TotalProseWords > 0 &&
                                     enReport.NonRealWords == 0 &&
                                     enReport.ValidWordRatio >= 0.85 &&
                                     enPass.AvgLogProb >= hiPass.AvgLogProb - 0.15;
        if (hiIsActuallyEnglish || hiUnattestedIsEnglish)
        {
            return enPass;
        }

        // If English pass had non-words or Hinglish cues and Hindi pass is valid Hinglish with good confidence, choose Hindi.
        var enAsMixed = RealWordValidator.AnalyzeTranscript(enPass.Text, "hinglish-en", dictionary);
        bool enIsActuallyHindi = (enAsMixed.NonRealWords > 0 || RealWordValidator.ContainsHinglishCue(enPass.Text) || enPass.AvgLogProb < -0.60) &&
                                 deva.NativeHindiWords > 0 &&
                                 deva.UnattestedWords == 0 &&
                                 hiPass.AvgLogProb >= enPass.AvgLogProb - 0.08 &&
                                 (RealWordValidator.ContainsHinglishCue(hiRoman) || deva.NativeHindiWords >= 2);
        if (enIsActuallyHindi)
        {
            if (deva.EnglishLoanwords > 0 || deva.UnattestedWords > 0)
            {
                alternateText = enPass.Text.Trim();
            }
            return hiPass;
        }

        // Mixed speech on Hindi primary: preserve English alternate draft for dual-draft alignment.
        if (firstLanguage == "hi" && (deva.EnglishLoanwords > 0 || deva.UnattestedWords > 0) &&
            enReport.ValidEnglishWords > 0 && enReport.ValidWordRatio >= 0.65)
        {
            alternateText = enPass.Text.Trim();
        }

        return first;
    }

    private static bool NeedsAutoEnglishRescue(LocalPassOutcome pass, IReadOnlyList<DictionaryEntry> dictionary)
    {
        if (pass.Uncertain || string.IsNullOrWhiteSpace(pass.Text)) return true;
        if (pass.AvgLogProb < -0.60) return true;
        if (!HinglishTransliterator.ContainsDevanagari(pass.Text) &&
            pass.Text.All(c => c <= '\u024F' || !char.IsLetter(c)))
        {
            var report = RealWordValidator.AnalyzeTranscript(pass.Text, "hinglish-en", dictionary);
            return report.HasGibberish;
        }
        return false;
    }

    private static bool IsCleanerEnglishPass(LocalPassOutcome enPass, LocalPassOutcome original, IReadOnlyList<DictionaryEntry> dictionary)
    {
        if (enPass.Uncertain || string.IsNullOrWhiteSpace(enPass.Text)) return false;
        if (original.Uncertain || string.IsNullOrWhiteSpace(original.Text)) return true;

        var enReport = RealWordValidator.AnalyzeTranscript(enPass.Text, "en", dictionary);
        var origReport = RealWordValidator.AnalyzeTranscript(original.Text, "hinglish-en", dictionary);
        return enReport.UnrecognizedWords < origReport.UnrecognizedWords &&
               enReport.ValidWordRatio >= 0.85 &&
               enPass.AvgLogProb >= original.AvgLogProb - 0.05;
    }

    private static double ComputeSegmentAverageLogProb(SegmentData segment)
    {
        var words = segment.Tokens.Where(token => token.Text?.StartsWith("[_", StringComparison.Ordinal) != true);
        return words.Select(token => (double)token.ProbabilityLog)
            .DefaultIfEmpty(double.NegativeInfinity).Average();
    }

    internal static int ResolveOptimalThreads(AppSettings settings)
    {
        if (settings.LowEndPcMode)
        {
            int requested = settings.LocalCpuThreads > 0 ? settings.LocalCpuThreads : 2;
            return Math.Clamp(requested, 1, Math.Clamp(Environment.ProcessorCount - 1, 1, 2));
        }

        if (settings.LocalCpuThreads > 0)
        {
            return settings.LocalCpuThreads;
        }

        int cores = Environment.ProcessorCount;
        if (cores <= 2)
        {
            return Math.Max(1, cores);
        }

        // Leaving 1 logical processor free prevents HyperThread & Windows GUI contention
        // (measured ~28% faster on 2C/4T CPUs than saturating all 4 threads).
        return Math.Clamp(cores - 1, 2, 6);
    }

    internal static int? ComputeAudioContextSize(int sampleCount)
    {
        double durationSec = sampleCount / (double)WavEncoder.TargetSampleRate;
        if (durationSec >= 22.0)
        {
            return null;
        }

        // Whisper encoder runs at ~50 audio-context frames/sec. Sizing tightly avoids
        // attending over 30s of empty zero-padding on short dictations.
        int rawFrames = (int)Math.Ceiling(durationSec * 52.0) + 64;
        int alignedFrames = ((rawFrames + 63) / 64) * 64;
        return Math.Clamp(alignedFrames, 256, 1472);
    }

    internal static bool IsLowConfidence(SegmentData segment)
    {
        // Whisper uses -1 as the default average log-probability threshold. Exclude
        // timestamp/control tokens, which can be certain even when the words are guesses.
        double averageLogProbability = ComputeSegmentAverageLogProb(segment);
        return !double.IsFinite(averageLogProbability) || averageLogProbability < -1;
    }

    internal static string FindUncertainEnglishWords(WhisperToken[] tokens, IReadOnlyList<DictionaryEntry> dictionary)
    {
        // A clear English sentence can hide a single invented word. Check only words
        // containing a very unlikely subword (p < 0.1) and assembled from several tokens.
        var text = new StringBuilder();
        var weakPieces = new List<(int Start, int End)>();
        foreach (var token in tokens)
        {
            if (token.Text is not { Length: > 0 } piece || piece.StartsWith("[_", StringComparison.Ordinal)) continue;
            int start = text.Length;
            text.Append(piece);
            if (token.ProbabilityLog < -2.302585f && piece.Any(char.IsAsciiLetter))
            {
                int leadingSpaces = piece.Length - piece.TrimStart().Length;
                weakPieces.Add((start + leadingSpaces, text.Length));
            }
        }
        if (weakPieces.Count == 0) return string.Empty;

        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in Regex.Matches(text.ToString(), @"(?<![\w'’@/.-])[A-Za-z]{4,}(?![\w'’@/-]|\.[a-zA-Z])"))
        {
            int end = match.Index + match.Length;
            if (!weakPieces.Any(p => p.Start < end && p.End > match.Index && (p.Start > match.Index || p.End < end)))
                continue;
            string word = match.Value;
            if (HinglishTransliterator.IsKnownRomanWord(word) || word.All(char.IsUpper)) continue;
            // Preserve both sides of vocabulary and snippet entries, including multi-word names.
            string boundary = $@"\b{word}\b";
            if (dictionary.Any(e => e.Enabled &&
                (Regex.IsMatch(e.Trigger ?? "", boundary, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ||
                 Regex.IsMatch(e.Replacement ?? "", boundary, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))))
                continue;
            candidates.Add(word.ToLowerInvariant());
        }

        return string.Join(' ', candidates);
    }

    private void EnsureFactoryLoadedLocked(string modelPath)
    {
        if (_factory is not null && string.Equals(_loadedModelPath, modelPath, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _factory?.Dispose();
        _factory = WhisperFactory.FromPath(modelPath);
        _loadedModelPath = modelPath;
    }

    public void Unload()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            _loadGate.Wait();
            try
            {
                UnloadLocked();
            }
            finally
            {
                _loadGate.Release();
            }
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private void ScheduleIdleUnloadLocked(int idleSeconds)
    {
        CancelIdleTimerLocked();

        if (idleSeconds == 0)
        {
            UnloadLocked();
            return;
        }

        if (idleSeconds < 0)
        {
            return;
        }

        int generation = _idleGeneration;
        _idleTimer = new Timer(
            _ => TryIdleUnload(generation),
            null,
            TimeSpan.FromSeconds(idleSeconds),
            Timeout.InfiniteTimeSpan);
    }

    private void TryIdleUnload(int generation)
    {
        // Never block a timer thread on the load gate. If a transcription holds it, that
        // transcription will reschedule the idle timer when it finishes, so this stale
        // timer must simply do nothing. This also prevents an in-flight timer callback
        // from unloading a model that was just warmed for a new take.
        bool entered;
        try
        {
            entered = _loadGate.Wait(0);
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        if (!entered)
        {
            return;
        }

        try
        {
            if (_disposed || generation != _idleGeneration)
            {
                return;
            }

            UnloadLocked();
        }
        finally
        {
            try
            {
                _loadGate.Release();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    private void CancelIdleTimerLocked()
    {
        _idleTimer?.Dispose();
        _idleTimer = null;
        _idleGeneration++;
    }

    private void UnloadLocked()
    {
        CancelIdleTimerLocked();
        _factory?.Dispose();
        _factory = null;
        _loadedModelPath = null;
        GC.Collect(1, GCCollectionMode.Optimized);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _loadGate.Wait();
        try { UnloadLocked(); }
        finally { _loadGate.Release(); }
    }
}
