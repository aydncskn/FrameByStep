using System.Buffers.Text;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Unicode;
using OpenSteps.Core.Localization;
using OpenSteps.Core.Models;

namespace OpenSteps.Core.Services;

public sealed class SingleHtmlExporter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly HtmlEncoder ViewerTextEncoder = HtmlEncoder.Create(UnicodeRanges.All);

    public Task<ExportResult> ExportAsync(RecordingSession session, string outputFilePath, CancellationToken cancellationToken = default)
    {
        return ExportAsync(session, outputFilePath, LocalizedText.Turkish, LocalizedText.English, cancellationToken);
    }

    public Task<ExportResult> ExportAsync(RecordingSession session, string outputFilePath, LocalizedText text, CancellationToken cancellationToken)
    {
        return ExportAsync(session, outputFilePath, text, text, cancellationToken);
    }

    private static async Task<ExportResult> ExportAsync(
        RecordingSession session,
        string outputFilePath,
        LocalizedText viewerText,
        LocalizedText warningText,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var steps = session.Steps.OrderBy(step => step.ActionType == StepActionType.RecordingResult).ToArray();
        var warnings = new List<string>();
        using var stream = typeof(SingleHtmlExporter).Assembly.GetManifestResourceStream("OpenSteps.SingleHtmlViewer.html")!;
        using var reader = new StreamReader(stream);
        var template = await reader.ReadToEndAsync(cancellationToken);
        var sessionTitle = string.IsNullOrWhiteSpace(session.Title) ? warningText.Get("GuideTitleFallback") : session.Title.Trim();
        var viewerLabels = new
        {
            stepNumber = viewerText.Get("StepNumber"),
            stepCard = viewerText.Get("HtmlStepCard"),
            stepCounter = viewerText.Get("HtmlStepCounter"),
            stepImageAlt = viewerText.Get("HtmlStepImageAlt"),
            missingThumbnail = viewerText.Get("HtmlMissingThumbnail"),
            fullscreen = viewerText.Get("HtmlFullscreen"),
            exitFullscreen = viewerText.Get("HtmlExitFullscreen")
        };

        // Replace in one pass so placeholder-like user text remains literal.
        string Render(string part) => Regex.Replace(part, @"\{\{(TITLE|LANG|VIEWER_LABELS|Html\w+|Close)\}\}", match => match.Groups[1].Value switch
        {
            "TITLE" => HtmlEncoder.Default.Encode(sessionTitle),
            "LANG" => viewerText.Culture.TwoLetterISOLanguageName,
            "VIEWER_LABELS" => JsonSerializer.Serialize(viewerLabels, JsonOptions),
            "HtmlSteps" => ViewerTextEncoder.Encode(viewerText.Format("HtmlSteps", steps.Length)),
            var key => ViewerTextEncoder.Encode(viewerText.Get(key))
        });
        var fullPath = Path.GetFullPath(outputFilePath);
        var parts = template.Split("{{STEP_DATA}}");
        var temporary = Path.Combine(Path.GetDirectoryName(fullPath)!, Path.GetRandomFileName());
        var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, useAsync: true);
        try
        {
            await using (output)
            {
                await output.WriteAsync(Encoding.UTF8.GetBytes(Render(parts[0])), cancellationToken).ConfigureAwait(false);
                await WriteStepsAsync(output, steps, viewerText, warningText, warnings, cancellationToken).ConfigureAwait(false);
                await output.WriteAsync(Encoding.UTF8.GetBytes(Render(parts[1])), cancellationToken).ConfigureAwait(false);
            }
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, fullPath, overwrite: true);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }

        return new ExportResult
        {
            ExportFolder = Path.GetDirectoryName(fullPath)!,
            SingleHtmlPath = fullPath,
            OutputPaths = [fullPath],
            Warnings = warnings
        };
    }

    private static async Task WriteStepsAsync(Stream output, RecordedStep[] steps, LocalizedText viewerText,
        LocalizedText warningText, List<string> warnings, CancellationToken cancellationToken)
    {
        const int chunkSize = 48 * 1024;
        var buffer = new byte[Base64.GetMaxEncodedToUtf8Length(chunkSize)];
        await using var writer = new Utf8JsonWriter(output);
        writer.WriteStartArray();
        var number = 0;
        foreach (var step in steps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            number++;
            var title = string.IsNullOrWhiteSpace(step.DisplayTitle) ? viewerText.Format("StepNumber", number) : step.DisplayTitle;
            var description = string.IsNullOrWhiteSpace(step.UserDescription)
                ? title
                : $"{title}\n{step.UserDescription}";
            writer.WriteStartObject();
            writer.WriteNumber("number", number);
            writer.WriteString("description", description);
            writer.WritePropertyName("src");
            var screenshotPath = step.EffectiveScreenshotPath;
            var hasImage = File.Exists(screenshotPath);
            if (hasImage)
            {
                await using var image = new FileStream(screenshotPath!, FileMode.Open, FileAccess.Read, FileShare.Read, 1, useAsync: true);
                writer.WriteStringValueSegment("data:image/png;base64,"u8, false);
                // Full chunks must be multiples of three so only the final chunk has padding.
                int read;
                var chunk = buffer.AsMemory(0, chunkSize);
                while ((read = await image.ReadAtLeastAsync(chunk, chunkSize, false, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    Base64.EncodeToUtf8InPlace(buffer, read, out var written);
                    writer.WriteStringValueSegment(buffer.AsSpan(0, written), false);
                    await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
                }
                writer.WriteStringValueSegment(""u8, true);
            }
            else
            {
                writer.WriteNullValue();
                if (!string.IsNullOrWhiteSpace(screenshotPath))
                {
                    warnings.Add(warningText.Format("HtmlMissingScreenshot", number));
                }
            }

            ClickPosition? click = null;
            if (hasImage && step.AnimateClick
                && step.ScreenshotWidth is > 0 and var width && step.ScreenshotHeight is > 0 and var height
                && step.LocalClickX is >= 0 and var x && x < width
                && step.LocalClickY is >= 0 and var y && y < height)
            {
                click = new ClickPosition((double)x / width, (double)y / height);
            }
            writer.WritePropertyName("click");
            JsonSerializer.Serialize(writer, click, JsonOptions);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private sealed record ClickPosition(double X, double Y);
}
