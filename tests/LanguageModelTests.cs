using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

using LiveCaptionsTranslator.apis;
using LiveCaptionsTranslator.models;
using LiveCaptionsTranslator.utils;

namespace LiveCaptionsTranslator.Tests
{
    public class PromptBuilderTests
    {
        [Theory]
        [InlineData("Translate to {0}.", "Translate to English.")]
        [InlineData("Translate to {language}: {text}", "Translate to English: こんにちは")]
        // These used to fail with "Input string was not in a correct format".
        [InlineData("Answer as {\"translation\": ...} in {0}", "Answer as {\"translation\": ...} in English")]
        [InlineData("{1} } {", "{1} } {")]
        [InlineData("Keep {{braces}} in {0}", "Keep {braces} in English")]
        public void Fills_in_the_prompt(string prompt, string expected)
        {
            Assert.Equal(expected, PromptBuilder.FormatPrompt(prompt, "English", "こんにちは"));
        }

        [Fact]
        public void Contexts_are_in_the_order_in_which_they_were_spoken()
        {
            var messages = PromptBuilder.BuildMessages(new PromptRequest("To {0}", "English", "三")
            {
                Contexts = [("一", "One"), ("二", "Two")]
            });
            Assert.Equal(
                ["system: To English", "user: 🔤 一 🔤", "assistant: One", "user: 🔤 二 🔤", "assistant: Two", "user: 🔤 三 🔤"],
                messages.Select(message => $"{message.role}: {message.content}"));
        }

        [Fact]
        public void Glossary_terms_are_added_to_the_prompt()
        {
            string prompt = PromptBuilder.BuildSystemPrompt(new PromptRequest("To {0}", "English", "text")
            {
                Terms = new Glossary("スパチャ | スーパーチャット = Super Chat").FindTerms("スパチャありがとう")
            });
            Assert.EndsWith("- スパチャ / スーパーチャット = Super Chat", prompt);
        }

        [Theory]
        [InlineData("en-US", "English")]
        [InlineData("de-DE", "German (Germany)")]
        [InlineData("Klingon", "Klingon")]
        [InlineData("xx-YY", "xx-YY")]
        public void Languages_are_named(string tag, string expected)
        {
            Assert.Equal(expected, LanguageNames.ForPrompt(tag));
        }
    }

    public class LLMClientTests
    {
        private static async Task<(LLMClient.Reply reply, List<string> progress)> ReadStream(string body)
        {
            var progress = new List<string>();
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(body));
            return (await LLMClient.ReadStream(stream, progress.Add, null, default), progress);
        }

        [Fact]
        public async Task Reads_the_events_of_OpenRouter()
        {
            var (reply, progress) = await ReadStream(
                ": OPENROUTER PROCESSING\n\n" +
                "data: {\"choices\":[{\"delta\":{\"role\":\"assistant\",\"content\":\"\"}}]}\n\n" +
                "data: {\"choices\":[{\"delta\":{\"content\":\"Hello\"}}]}\r\n\r\n" +
                "data: {\"choices\":[{\"delta\":{\"content\":\" everyone\"}}]}\n\n" +
                "data: {\"choices\":[{\"delta\":{\"content\":\"\"},\"finish_reason\":\"stop\"}]}\n\n" +
                "data: {\"choices\":[],\"usage\":{\"total_tokens\":5}}\n\n" +
                "data: [DONE]\n\n");
            Assert.Equal(new LLMClient.Reply("Hello everyone"), reply);
            Assert.Equal(["Hello", "Hello everyone"], progress);
        }

        [Fact]
        public async Task Reads_the_lines_of_Ollama()
        {
            var (reply, _) = await ReadStream(
                "{\"message\":{\"role\":\"assistant\",\"content\":\"Hello\"},\"done\":false}\n" +
                "{\"message\":{\"role\":\"assistant\",\"content\":\" there\"},\"done\":false}\n" +
                "{\"message\":{\"role\":\"assistant\",\"content\":\"\"},\"done\":true,\"load_duration\":99999999999}\n");
            Assert.Equal("Hello there", reply.Text);
        }

        [Fact]
        public async Task Thinking_is_never_shown()
        {
            var (reply, progress) = await ReadStream(string.Concat(
                new[] { "<th", "ink>The user", " wants</think>\n\n", "Hello" }.Select(delta =>
                    $"data: {JsonSerializer.Serialize(new { choices = new[] { new { delta = new { content = delta } } } })}\n\n")));
            Assert.Equal("Hello", reply.Text);
            Assert.Equal(["", "", "", "Hello"], progress);
        }

        [Fact]
        public async Task An_error_in_the_middle_of_the_stream_is_reported()
        {
            var (reply, _) = await ReadStream(
                "data: {\"choices\":[{\"delta\":{\"content\":\"Hel\"}}]}\n\n" +
                "data: {\"error\":{\"code\":502,\"message\":\"Provider disconnected\"},\"choices\":[]}\n\n");
            Assert.Equal("Provider disconnected", reply.Error);
        }

        [Theory]
        [InlineData("{\"choices\":[{\"message\":{\"content\":\"🔤 Hello\\nthere 🔤\"}}]}", "Hello there", null)]
        [InlineData("{\"output\":[{\"type\":\"reasoning\",\"content\":\"hm\"},{\"type\":\"message\",\"content\":\"Hello\"}]}",
            "Hello", null)]
        [InlineData("{\"error\":{\"message\":\"No credits\"}}", "", "No credits")]
        [InlineData("{\"choices\":[{\"message\":{\"content\":null}}]}", "", "Unexpected response format")]
        [InlineData("{\"choices\":[{\"message\":{\"content\":\"\"}}]}", "", "The model returned no text.")]
        public void Reads_complete_answers(string json, string text, string? error)
        {
            Assert.Equal(new LLMClient.Reply(text, error), LLMClient.ParseReply(json));
        }

        private static string FreeUrl()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";
        }

        private static async Task<T> WithServer<T>(Func<HttpListenerContext, string, Task> answer, Func<string, Task<T>> test)
        {
            string url = FreeUrl();
            using var server = new HttpListener();
            server.Prefixes.Add(url);
            server.Start();
            _ = Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        var context = await server.GetContextAsync();
                        string body = await new StreamReader(context.Request.InputStream).ReadToEndAsync();
                        await answer(context, body);
                    }
                }
                catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or IOException)
                {
                }
            });
            return await test(url);
        }

        private static object Request() => LLMRequestDataFactory.Create("OpenRouter", "model",
            [new BaseLLMConfig.Message { role = "user", content = "こんにちは" }], 0.3);

        [Fact]
        public async Task Text_arrives_while_the_server_is_still_writing()
        {
            var firstText = new TaskCompletionSource();
            string? sentBody = null, sentKey = null;
            var reply = await WithServer(async (context, body) =>
            {
                (sentBody, sentKey) = (body, context.Request.Headers["Authorization"]);
                context.Response.ContentType = "text/event-stream";
                async Task Write(string text)
                {
                    await context.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(
                        $"data: {{\"choices\":[{{\"delta\":{{\"content\":\"{text}\"}}}}]}}\n\n"));
                    await context.Response.OutputStream.FlushAsync();
                }
                await Write("Hello");
                await firstText.Task.WaitAsync(TimeSpan.FromSeconds(5));
                await Write(" everyone");
                context.Response.Close();
            }, url => LLMClient.SendAsync(url, "Bearer key", Request(), TimeSpan.FromSeconds(5),
                _ => firstText.TrySetResult(), default));

            Assert.Equal("Hello everyone", reply.Text);
            Assert.Null(reply.Error);
            Assert.Equal("Bearer key", sentKey);
            using var json = JsonDocument.Parse(sentBody!);
            Assert.True(json.RootElement.GetProperty("stream").GetBoolean());
            Assert.Equal("こんにちは", json.RootElement.GetProperty("messages")[0].GetProperty("content").GetString());
        }

        [Fact]
        public async Task The_reason_of_an_HTTP_error_is_shown()
        {
            var reply = await WithServer(async (context, _) =>
            {
                context.Response.StatusCode = 429;
                await context.Response.OutputStream.WriteAsync(
                    "{\"error\":{\"message\":\"Rate limit exceeded\",\"code\":429}}"u8.ToArray());
                context.Response.Close();
            }, url => LLMClient.SendAsync(url, null, Request(), TimeSpan.FromSeconds(5), null, default));
            Assert.Equal("HTTP Error 429 - TooManyRequests: Rate limit exceeded", reply.Error);
        }

        [Fact]
        public async Task A_silent_server_is_a_timeout_and_not_a_cancellation()
        {
            var reply = await WithServer((_, _) => Task.Delay(3000),
                url => LLMClient.SendAsync(url, null, Request(), TimeSpan.FromMilliseconds(200), null, default));
            Assert.StartsWith("No answer within 0.2 seconds", reply.Error);
        }

        [Fact]
        public async Task A_cancelled_request_throws()
        {
            using var source = new CancellationTokenSource(200);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => WithServer((_, _) => Task.Delay(3000),
                url => LLMClient.SendAsync(url, null, Request(), TimeSpan.FromSeconds(5), null, source.Token)));
        }

        [Theory]
        [InlineData("127.0.0.1")]
        [InlineData("::1")]
        public async Task Localhost_is_reached_at_once_whichever_address_the_server_listens_on(string address)
        {
            using var server = new TcpListener(IPAddress.Parse(address), 0);
            server.Start();
            _ = Task.Run(async () =>
            {
                using var connection = await server.AcceptTcpClientAsync();
                var stream = connection.GetStream();
                await stream.ReadAsync(new byte[4096]);
                await stream.WriteAsync(
                    "HTTP/1.1 200 OK\r\nContent-Length: 31\r\n\r\n{\"message\":{\"content\":\"Hello\"}}"u8.ToArray());
                // Keep the connection open until the client has read the answer.
                await stream.ReadAsync(new byte[4096]);
            });
            // Windows needs 2 seconds to notice that nobody listens on the other address.
            var reply = await LLMClient.SendAsync($"http://localhost:{((IPEndPoint)server.LocalEndpoint).Port}/", null,
                Request(), TimeSpan.FromSeconds(1.5), null, default);
            Assert.Equal("Hello", reply.Text);
        }

        [Fact]
        public async Task A_wrong_address_is_an_error()
        {
            var reply = await LLMClient.SendAsync("", null, Request(), TimeSpan.FromSeconds(5), null, default);
            Assert.NotNull(reply.Error);
        }
    }
}
