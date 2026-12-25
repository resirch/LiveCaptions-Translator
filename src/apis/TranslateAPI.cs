using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Security.Cryptography;

using LiveCaptionsTranslator.models;
using LiveCaptionsTranslator.utils;

namespace LiveCaptionsTranslator.apis
{
    public static class TranslateAPI
    {
        /*
         * The key of this field is used as the content for `translateAPIBox` in the `SettingPage`.
         * If you'd like to add a new API, please insert the key-value pair here.
         */
        public static readonly Dictionary<string, Func<string, CancellationToken, Task<string>>>
            TRANSLATE_FUNCTIONS = new()
        {
            { "Google", Google },
            { "Google2", Google2 },
            { "Ollama", Ollama },
            { "OpenAI", OpenAI },
            { "LMStudio", LMStudio },
            { "DeepL", DeepL },
            { "OpenRouter", OpenRouter },
            { "Youdao", Youdao },
            { "MTranServer", MTranServer },
            { "Baidu", Baidu },
            { "LibreTranslate", LibreTranslate },
        };
        public static readonly List<string> LLM_BASED_APIS = new()
        {
            "Ollama", "OpenAI", "OpenRouter", "LMStudio"
        };
        public static readonly List<string> NO_CONFIG_APIS = new()
        {
            "Google", "Google2"
        };

        public static readonly List<string> LOCAL_APIS = new()
        {
            "Ollama", "LMStudio"
        };

        public static bool IsLLMBased => IsLLM(Translator.Setting.ApiName);
        // A model on this PC answers one request after another, so more at once would only wait there.
        public static int MaxParallel => LOCAL_APIS.Contains(Translator.Setting.ApiName) ? 1 : 3;
        public static TimeSpan RequestTimeout => TimeSpan.FromSeconds(Translator.Setting.RequestTimeout);

        private static readonly HttpClient client = new HttpClient(LocalConnection.CreateHandler())
        {
            // Every request has its own timeout, see `SendAsync`.
            Timeout = Timeout.InfiniteTimeSpan
        };
        private static int openai_fallback_index = 0;

        public static bool IsLLM(string apiName) => LLM_BASED_APIS.Contains(apiName);

        // Builds a new request each time instead of changing client.DefaultRequestHeaders, which is shared by all
        // concurrent requests: one translation clearing the headers while another is being sent caused random 401s.
        private static Task<HttpResponseMessage> PostAsync(string url, HttpContent content, string? authorization,
            CancellationToken token)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
            if (!string.IsNullOrEmpty(authorization))
                request.Headers.TryAddWithoutValidation("Authorization", authorization);
            return SendAsync(request, token);
        }

        private static async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeoutSource.CancelAfter(RequestTimeout);
            return await client.SendAsync(request, timeoutSource.Token);
        }

        /// <summary>
        /// The prompt of the selected config, or the shared one if it has none.
        /// </summary>
        public static string GetPrompt(string apiName)
        {
            string? prompt = (Translator.Setting[apiName] as BaseLLMConfig)?.Prompt;
            return string.IsNullOrWhiteSpace(prompt) ? Translator.Setting.Prompt : prompt;
        }

        /// <param name="onProgress">Gets the text so far while the model is writing it.</param>
        /// <returns>The translation, or a message that starts with "[ERROR]".</returns>
        public static async Task<string> TranslateWithLLM(string apiName, PromptRequest prompt,
            Action<string>? onProgress, CancellationToken token)
        {
            var messages = PromptBuilder.BuildMessages(prompt);
            var reply = Translator.Setting[apiName] switch
            {
                OpenAIConfig config => await SendToOpenAI(config, messages, onProgress, token),
                OpenRouterConfig config => await LLMClient.SendAsync(
                    "https://openrouter.ai/api/v1/chat/completions", $"Bearer {config.ApiKey}",
                    LLMRequestDataFactory.Create("OpenRouter", config.ModelName, messages, config.Temperature),
                    RequestTimeout, onProgress, token),
                OllamaConfig config => await SendToOllama(config, messages, onProgress, token),
                LMStudioConfig config => await SendToLMStudio(config, prompt, token),
                _ => new LLMClient.Reply(string.Empty, $"{apiName} is not a language model.")
            };
            return reply.Error == null ? reply.Text : $"[ERROR] Translation Failed: {reply.Error}";
        }

        private static Task<string> TranslateWithLLM(string apiName, string text, CancellationToken token)
        {
            string language = LanguageNames.ForPrompt(Translator.Setting.TargetLanguage);
            return TranslateWithLLM(apiName, new PromptRequest(GetPrompt(apiName), language, text), null, token);
        }

        public static Task<string> OpenAI(string text, CancellationToken token = default) =>
            TranslateWithLLM("OpenAI", text, token);

        public static Task<string> OpenRouter(string text, CancellationToken token = default) =>
            TranslateWithLLM("OpenRouter", text, token);

        public static Task<string> Ollama(string text, CancellationToken token = default) =>
            TranslateWithLLM("Ollama", text, token);

        public static Task<string> LMStudio(string text, CancellationToken token = default) =>
            TranslateWithLLM("LMStudio", text, token);

        // Platforms differ in how thinking is turned off, and some reject what they do not know.
        // The first request they accept is kept for the next sentences.
        private static async Task<LLMClient.Reply> SendToOpenAI(OpenAIConfig config,
            List<BaseLLMConfig.Message> messages, Action<string>? onProgress, CancellationToken token)
        {
            int firstIndex = openai_fallback_index;
            LLMClient.Reply? firstReply = null;
            for (int i = 0; i < LLMRequestDataFactory.FallbackCount; i++)
            {
                int index = (firstIndex + i) % LLMRequestDataFactory.FallbackCount;
                var requestData = LLMRequestDataFactory.Create(index, config.ModelName, messages, config.Temperature);
                var reply = await LLMClient.SendAsync(TextUtil.NormalizeUrl(config.ApiUrl),
                    $"Bearer {config.ApiKey}", requestData, RequestTimeout, onProgress, token);
                if (reply.Status is not (HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity))
                {
                    openai_fallback_index = index;
                    return reply;
                }
                firstReply ??= reply;
            }
            openai_fallback_index = 0;
            return firstReply!;
        }

        private static Task<LLMClient.Reply> SendToOllama(OllamaConfig config,
            List<BaseLLMConfig.Message> messages, Action<string>? onProgress, CancellationToken token)
        {
            var requestData = LLMRequestDataFactory.Create("Ollama", config.ModelName, messages, config.Temperature);
            requestData.keep_alive = config.keep_alive;
            return LLMClient.SendAsync(TextUtil.NormalizeUrl(config.ApiUrl + "/api/chat"), null, requestData,
                RequestTimeout, onProgress, token);
        }

        private static Task<LLMClient.Reply> SendToLMStudio(LMStudioConfig config,
            PromptRequest prompt, CancellationToken token)
        {
            // This API takes one text instead of a list of messages.
            var lines = prompt.Contexts
                .Select(context => $"{PromptBuilder.Enclose(context.source)} → {context.translation}")
                .Append(PromptBuilder.Enclose(prompt.Text));
            var requestData = new
            {
                model = config.ModelName,
                system_prompt = PromptBuilder.BuildSystemPrompt(prompt),
                input = string.Join("\n", lines),
                temperature = config.Temperature
            };
            return LLMClient.SendAsync(TextUtil.NormalizeUrl(config.ApiUrl) + "/chat", null, requestData,
                RequestTimeout, null, token);
        }

        public static async Task<string> Google(string text, CancellationToken token = default)
        {
            var language = Translator.Setting?.TargetLanguage;

            string encodedText = Uri.EscapeDataString(text);
            var url = $"https://clients5.google.com/translate_a/t?" +
                      $"client=dict-chrome-ex&sl=auto&" +
                      $"tl={language}&" +
                      $"q={encodedText}";

            HttpResponseMessage response;
            try
            {
                response = await SendAsync(new HttpRequestMessage(HttpMethod.Get, url), token);
            }
            catch (OperationCanceledException)
            {
                if (!token.IsCancellationRequested)
                    return $"[ERROR] Translation Failed: {LLMClient.TimeoutMessage(RequestTimeout)}";
                throw;
            }
            catch (Exception ex)
            {
                return $"[ERROR] Translation Failed: {ex.Message}";
            }

            if (response.IsSuccessStatusCode)
            {
                string responseString = await response.Content.ReadAsStringAsync();

                var responseObj = JsonSerializer.Deserialize<List<List<string>>>(responseString);

                string translatedText = responseObj[0][0];
                return translatedText;
            }
            else
                return $"[ERROR] Translation Failed: HTTP Error - {response.StatusCode}";
        }

        public static async Task<string> Google2(string text, CancellationToken token = default)
        {
            string apiKey = "AIzaSyA6EEtrDCfBkHV8uU2lgGY-N383ZgAOo7Y";
            var language = Translator.Setting?.TargetLanguage;
            string strategy = "2";

            string encodedText = Uri.EscapeDataString(text);
            string url = $"https://dictionaryextension-pa.googleapis.com/v1/dictionaryExtensionData?" +
                         $"language={language}&" +
                         $"key={apiKey}&" +
                         $"term={encodedText}&" +
                         $"strategy={strategy}";

            var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("x-referer", "chrome-extension://mgijmajocgfcbeboacabfgobmjgjcoja");

            HttpResponseMessage response;
            try
            {
                response = await SendAsync(request, token);
            }
            catch (OperationCanceledException)
            {
                if (!token.IsCancellationRequested)
                    return $"[ERROR] Translation Failed: {LLMClient.TimeoutMessage(RequestTimeout)}";
                throw;
            }
            catch (Exception ex)
            {
                return $"[ERROR] Translation Failed: {ex.Message}";
            }

            if (response.IsSuccessStatusCode)
            {
                string responseBody = await response.Content.ReadAsStringAsync();

                using var jsonDoc = JsonDocument.Parse(responseBody);
                var root = jsonDoc.RootElement;

                if (root.TryGetProperty("translateResponse", out JsonElement translateResponse))
                {
                    string translatedText = translateResponse.GetProperty("translateText").GetString();
                    return translatedText;
                }
                else
                    return "[ERROR] Translation Failed: Unexpected API response format";
            }
            else
                return $"[ERROR] Translation Failed: HTTP Error - {response.StatusCode}";
        }

        public static async Task<string> DeepL(string text, CancellationToken token = default)
        {
            var config = Translator.Setting["DeepL"] as DeepLConfig;
            string language = DeepLConfig.SupportedLanguages.TryGetValue(
                Translator.Setting.TargetLanguage, out var langValue) ? langValue : Translator.Setting.TargetLanguage;
            string apiUrl = TextUtil.NormalizeUrl(config.ApiUrl);

            var requestData = new
            {
                text = new[] { text },
                target_lang = language
            };

            string jsonContent = JsonSerializer.Serialize(requestData);
            var content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            HttpResponseMessage response;
            try
            {
                response = await PostAsync(apiUrl, content, $"DeepL-Auth-Key {config?.ApiKey}", token);
            }
            catch (OperationCanceledException)
            {
                if (!token.IsCancellationRequested)
                    return $"[ERROR] Translation Failed: {LLMClient.TimeoutMessage(RequestTimeout)}";
                throw;
            }
            catch (Exception ex)
            {
                return $"[ERROR] Translation Failed: {ex.Message}";
            }

            if (response.IsSuccessStatusCode)
            {
                string responseString = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(responseString);

                if (doc.RootElement.TryGetProperty("translations", out var translations) &&
                    translations.ValueKind == JsonValueKind.Array && translations.GetArrayLength() > 0)
                {
                    return translations[0].GetProperty("text").GetString();
                }
                return "[ERROR] Translation Failed: No valid feedback";
            }
            else
                return $"[ERROR] Translation Failed: HTTP Error - {response.StatusCode}";
        }


        public static async Task<string> Youdao(string text, CancellationToken token = default)
        {
            var config = Translator.Setting["Youdao"] as YoudaoConfig;
            string language = YoudaoConfig.SupportedLanguages.TryGetValue(
                Translator.Setting.TargetLanguage, out var langValue) ? langValue : Translator.Setting.TargetLanguage;

            string salt = DateTime.Now.Millisecond.ToString();
            string sign = BitConverter.ToString(
                MD5.Create().ComputeHash(
                    Encoding.UTF8.GetBytes($"{config.AppKey}{text}{salt}{config.AppSecret}"))).Replace("-", "").ToLower();

            var parameters = new Dictionary<string, string>
            {
                ["q"] = text,
                ["from"] = "auto",
                ["to"] = language,
                ["appKey"] = config.AppKey,
                ["salt"] = salt,
                ["sign"] = sign
            };

            var content = new FormUrlEncodedContent(parameters);

            HttpResponseMessage response;
            try
            {
                response = await PostAsync(config.ApiUrl, content, null, token);
            }
            catch (OperationCanceledException)
            {
                if (!token.IsCancellationRequested)
                    return $"[ERROR] Translation Failed: {LLMClient.TimeoutMessage(RequestTimeout)}";
                throw;
            }
            catch (Exception ex)
            {
                return $"[ERROR] Translation Failed: {ex.Message}";
            }

            if (response.IsSuccessStatusCode)
            {
                string responseString = await response.Content.ReadAsStringAsync();
                var responseObj = JsonSerializer.Deserialize<YoudaoConfig.TranslationResult>(responseString);

                if (responseObj.errorCode != "0")
                    return $"[ERROR] Translation Failed: Youdao Error - {responseObj.errorCode}";

                return responseObj.translation?.FirstOrDefault() ?? "[ERROR] Translation Failed: No content";
            }
            else
            {
                return $"[ERROR] Translation Failed: HTTP Error - {response.StatusCode}";
            }
        }

        public static async Task<string> MTranServer(string text, CancellationToken token = default)
        {
            var config = Translator.Setting["MTranServer"] as MTranServerConfig;
            string targetLanguage = MTranServerConfig.SupportedLanguages.TryGetValue(
                Translator.Setting.TargetLanguage, out var langValue) ? langValue : Translator.Setting.TargetLanguage;
            string sourceLanguage = config.SourceLanguage;
            string apiUrl = TextUtil.NormalizeUrl(config.ApiUrl);

            var requestData = new
            {
                text = text,
                to = targetLanguage,
                from = sourceLanguage
            };

            string jsonContent = JsonSerializer.Serialize(requestData);
            var content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            HttpResponseMessage response;
            try
            {
                response = await PostAsync(apiUrl, content, $"Bearer {config?.ApiKey}", token);
            }
            catch (OperationCanceledException)
            {
                if (!token.IsCancellationRequested)
                    return $"[ERROR] Translation Failed: {LLMClient.TimeoutMessage(RequestTimeout)}";
                throw;
            }
            catch (Exception ex)
            {
                return $"[ERROR] Translation Failed: {ex.Message}";
            }

            if (response.IsSuccessStatusCode)
            {
                string responseString = await response.Content.ReadAsStringAsync();
                var responseObj = JsonSerializer.Deserialize<MTranServerConfig.Response>(responseString);
                return responseObj.result;
            }
            else
                return $"[ERROR] Translation Failed: HTTP Error - {response.StatusCode}";
        }

        public static async Task<string> Baidu(string text, CancellationToken token = default)
        {
            var config = Translator.Setting["Baidu"] as BaiduConfig;
            string language = BaiduConfig.SupportedLanguages.TryGetValue(
                Translator.Setting.TargetLanguage, out var langValue) ? langValue : Translator.Setting.TargetLanguage;

            string salt = DateTime.Now.Millisecond.ToString();
            string sign = BitConverter.ToString(
                MD5.Create().ComputeHash(
                    Encoding.UTF8.GetBytes($"{config.AppId}{text}{salt}{config.AppSecret}"))).Replace("-", "").ToLower();

            var parameters = new Dictionary<string, string>
            {
                ["q"] = text,
                ["from"] = "auto",
                ["to"] = language,
                ["appid"] = config.AppId,
                ["salt"] = salt,
                ["sign"] = sign
            };

            var content = new FormUrlEncodedContent(parameters);

            HttpResponseMessage response;
            try
            {
                response = await PostAsync(config.ApiUrl, content, null, token);
            }
            catch (OperationCanceledException)
            {
                if (!token.IsCancellationRequested)
                    return $"[ERROR] Translation Failed: {LLMClient.TimeoutMessage(RequestTimeout)}";
                throw;
            }
            catch (Exception ex)
            {
                return $"[ERROR] Translation Failed: {ex.Message}";
            }

            if (response.IsSuccessStatusCode)
            {
                string responseString = await response.Content.ReadAsStringAsync();
                var responseObj = JsonSerializer.Deserialize<BaiduConfig.TranslationResult>(responseString);

                if (responseObj.error_code is not null && responseObj.error_code != "0")
                    return $"[ERROR] Translation Failed: Baidu Error - {responseObj.error_code}";

                return responseObj.trans_result?.FirstOrDefault()?.dst ?? "[ERROR] Translation Failed: No content";
            }
            else
            {
                return $"[ERROR] Translation Failed: HTTP Error - {response.StatusCode}";
            }
        }

        public static async Task<string> LibreTranslate(string text, CancellationToken token = default)
        {
            var config = Translator.Setting["LibreTranslate"] as LibreTranslateConfig;
            string targetLanguage = LibreTranslateConfig.SupportedLanguages.TryGetValue(
                Translator.Setting.TargetLanguage, out var langValue) ? langValue : Translator.Setting.TargetLanguage;
            string apiUrl = TextUtil.NormalizeUrl(config.ApiUrl);

            var requestData = new
            {
                q = text,
                target = targetLanguage,
                source = "auto",
                format = "text",
                api_key = config?.ApiKey
            };

            string jsonContent = JsonSerializer.Serialize(requestData);
            var content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            HttpResponseMessage response;
            try
            {
                response = await PostAsync(apiUrl, content, null, token);
            }
            catch (OperationCanceledException)
            {
                if (!token.IsCancellationRequested)
                    return $"[ERROR] Translation Failed: {LLMClient.TimeoutMessage(RequestTimeout)}";
                throw;
            }
            catch (Exception ex)
            {
                return $"[ERROR] Translation Failed: {ex.Message}";
            }

            if (response.IsSuccessStatusCode)
            {
                string responseString = await response.Content.ReadAsStringAsync();
                var responseObj = JsonSerializer.Deserialize<LibreTranslateConfig.Response>(responseString);
                return responseObj.translatedText;
            }
            else
                return $"[ERROR] Translation Failed: HTTP Error - {response.StatusCode}";
        }
    }

    public class ConfigDictConverter : JsonConverter<Dictionary<string, List<TranslateAPIConfig>>>
    {
        public override Dictionary<string, List<TranslateAPIConfig>> Read(
            ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartObject)
                throw new JsonException("Expected a StartObject token.");
            var configs = new Dictionary<string, List<TranslateAPIConfig>>();

            reader.Read();
            while (reader.TokenType == JsonTokenType.PropertyName)
            {
                string key = reader.GetString();
                reader.Read();

                var configType = Type.GetType($"LiveCaptionsTranslator.models.{key}Config");
                TranslateAPIConfig config;

                if (reader.TokenType == JsonTokenType.StartArray)
                {
                    var list = new List<TranslateAPIConfig>();
                    reader.Read();

                    while (reader.TokenType != JsonTokenType.EndArray)
                    {
                        if (configType != null && typeof(TranslateAPIConfig).IsAssignableFrom(configType))
                            config = (TranslateAPIConfig)JsonSerializer.Deserialize(ref reader, configType, options);
                        else
                            config = (TranslateAPIConfig)JsonSerializer.Deserialize(ref reader, typeof(TranslateAPIConfig), options);

                        list.Add(config);
                        reader.Read();
                    }
                    configs[key] = list;
                }
                else
                    throw new JsonException("Expected a StartObject token or a StartArray token.");

                reader.Read();
            }

            if (reader.TokenType != JsonTokenType.EndObject)
                throw new JsonException("Expected an EndObject token.");
            return configs;
        }

        public override void Write(
            Utf8JsonWriter writer, Dictionary<string, List<TranslateAPIConfig>> value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            foreach (var kvp in value)
            {
                writer.WritePropertyName(kvp.Key);
                var configType = Type.GetType($"LiveCaptionsTranslator.models.{kvp.Key}Config");

                if (kvp.Value is IEnumerable<TranslateAPIConfig> configList)
                {
                    writer.WriteStartArray();
                    foreach (var config in configList)
                    {
                        if (configType != null && typeof(TranslateAPIConfig).IsAssignableFrom(configType))
                            JsonSerializer.Serialize(writer, config, configType, options);
                        else
                            JsonSerializer.Serialize(writer, config, typeof(TranslateAPIConfig), options);
                    }
                    writer.WriteEndArray();
                }
                else
                    throw new JsonException($"Unsupported config type: {kvp.Value.GetType()}");
            }
            writer.WriteEndObject();
        }
    }
}
