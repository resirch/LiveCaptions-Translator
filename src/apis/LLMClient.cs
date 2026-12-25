using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;

using LiveCaptionsTranslator.models;
using LiveCaptionsTranslator.utils;

namespace LiveCaptionsTranslator.apis
{
    /// <summary>
    /// Sends requests to language models and reads the answer, at once or word by word.
    /// </summary>
    public static class LLMClient
    {
        /// <param name="Error">Null if the request succeeded.</param>
        public sealed record Reply(string Text, string? Error = null, HttpStatusCode? Status = null);

        private const int MAX_ERROR_LENGTH = 300;

        private static readonly HttpClient client = new(LocalConnection.CreateHandler())
        {
            // Every request has its own timeout.
            Timeout = Timeout.InfiniteTimeSpan
        };

        /// <param name="timeout">The longest time without any new text.</param>
        /// <param name="onProgress">Gets the text so far whenever the model has written more. Turns on streaming.</param>
        public static async Task<Reply> SendAsync(string url, string? authorization, object requestData,
            TimeSpan timeout, Action<string>? onProgress, CancellationToken token)
        {
            if (requestData is BaseLLMRequestData llmRequestData)
                llmRequestData.stream = onProgress != null;

            using var request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Content = new StringContent(
                JsonSerializer.Serialize(requestData, requestData.GetType()), Encoding.UTF8, "application/json");
            if (!string.IsNullOrEmpty(authorization))
                request.Headers.TryAddWithoutValidation("Authorization", authorization);

            using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeoutSource.CancelAfter(timeout);
            try
            {
                using var response = await client.SendAsync(
                    request, HttpCompletionOption.ResponseHeadersRead, timeoutSource.Token);
                if (!response.IsSuccessStatusCode)
                {
                    string body = await response.Content.ReadAsStringAsync(timeoutSource.Token);
                    return new Reply(string.Empty, DescribeError(response.StatusCode, body), response.StatusCode);
                }

                string? mediaType = response.Content.Headers.ContentType?.MediaType;
                bool isStream = mediaType is "text/event-stream" or "application/x-ndjson";
                await using var stream = await response.Content.ReadAsStreamAsync(timeoutSource.Token);
                var reply = isStream
                    ? await ReadStream(stream, onProgress, () => timeoutSource.CancelAfter(timeout), timeoutSource.Token)
                    : ParseReply(await new StreamReader(stream, Encoding.UTF8).ReadToEndAsync(timeoutSource.Token));
                return reply with { Status = response.StatusCode };
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                return new Reply(string.Empty, TimeoutMessage(timeout));
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException
                                           or InvalidOperationException or UriFormatException)
            {
                return new Reply(string.Empty, ex.Message);
            }
        }

        public static string TimeoutMessage(TimeSpan timeout) =>
            $"No answer within {timeout.TotalSeconds:0.#} seconds. Please use a faster API, " +
            $"raise the timeout or check the network connection.";

        /// <summary>
        /// Reads server-sent events (`data: {...}`, OpenAI and OpenRouter) or one JSON object per line (Ollama).
        /// </summary>
        public static async Task<Reply> ReadStream(Stream stream, Action<string>? onProgress,
            Action? onReceived, CancellationToken token)
        {
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var text = new StringBuilder();

            while (await reader.ReadLineAsync(token) is { } line)
            {
                line = line.Trim();
                if (line.StartsWith("data:", StringComparison.Ordinal))
                    line = line.Substring("data:".Length).TrimStart();
                if (line == "[DONE]")
                    break;
                // Event names, and comments such as `: OPENROUTER PROCESSING`, which keep the connection open.
                if (!line.StartsWith('{'))
                    continue;

                using var document = JsonDocument.Parse(line);
                if (FindError(document.RootElement) is { } error)
                    return new Reply(string.Empty, error);
                string? delta = FindText(document.RootElement);
                if (string.IsNullOrEmpty(delta))
                    continue;

                onReceived?.Invoke();
                text.Append(delta);
                onProgress?.Invoke(CleanUp(text.ToString()));
            }
            return ToReply(text.ToString());
        }

        public static Reply ParseReply(string json)
        {
            using var document = JsonDocument.Parse(json);
            // OpenRouter also reports errors of the provider with the status 200.
            if (FindError(document.RootElement) is { } error)
                return new Reply(string.Empty, error);
            return FindText(document.RootElement) is { } text
                ? ToReply(text)
                : new Reply(string.Empty, "Unexpected response format");
        }

        /// <summary>
        /// Removes what does not belong to the translation: thinking, the 🔤 marks and line breaks.
        /// </summary>
        public static string CleanUp(string text)
        {
            text = RegexPatterns.ModelThinking().Replace(text, string.Empty).TrimStart();
            // Still thinking, or cut off while thinking.
            const string thinkTag = "<think>";
            if (text.StartsWith(thinkTag, StringComparison.Ordinal) ||
                (text.Length > 0 && thinkTag.StartsWith(text, StringComparison.Ordinal)))
                return string.Empty;
            return RegexPatterns.LineBreaks().Replace(text.Replace("🔤", string.Empty), " ").Trim();
        }

        private static Reply ToReply(string text)
        {
            text = CleanUp(text);
            return text.Length > 0 ? new Reply(text) : new Reply(string.Empty, "The model returned no text.");
        }

        private static string? FindText(JsonElement root)
        {
            // OpenAI, OpenRouter: choices[0].message.content, or choices[0].delta.content while streaming
            if (root.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array)
            {
                if (choices.GetArrayLength() == 0)
                    return null;
                var choice = choices[0];
                return FindContent(choice, "delta") ?? FindContent(choice, "message");
            }
            // LM Studio: { "output": [ { "type": "message", "content": "..." }, ... ] }
            if (root.TryGetProperty("output", out var output) && output.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in output.EnumerateArray())
                    if (item.TryGetProperty("type", out var type) && type.GetString() == "message" &&
                        item.TryGetProperty("content", out var content))
                        return content.GetString() ?? string.Empty;
                return null;
            }
            // Ollama: message.content
            return FindContent(root, "message");
        }

        private static string? FindContent(JsonElement element, string name)
        {
            return element.TryGetProperty(name, out var message) && message.ValueKind == JsonValueKind.Object &&
                   message.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String
                ? content.GetString()
                : null;
        }

        private static string? FindError(JsonElement root)
        {
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("error", out var error))
                return null;
            return error.ValueKind switch
            {
                JsonValueKind.String => Shorten(error.GetString()!),
                JsonValueKind.Object => Shorten(
                    error.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String
                        ? message.GetString()!
                        : error.GetRawText()),
                _ => null
            };
        }

        private static string DescribeError(HttpStatusCode status, string body)
        {
            string? details = null;
            try
            {
                using var document = JsonDocument.Parse(body);
                details = FindError(document.RootElement);
            }
            catch (JsonException)
            {
            }
            details ??= Shorten(body);
            string error = $"HTTP Error {(int)status} - {status}";
            return details.Length > 0 ? $"{error}: {details}" : error;
        }

        private static string Shorten(string text)
        {
            text = RegexPatterns.LineBreaks().Replace(text, " ").Trim();
            return text.Length > MAX_ERROR_LENGTH ? text.Substring(0, MAX_ERROR_LENGTH) + "…" : text;
        }
    }
}
