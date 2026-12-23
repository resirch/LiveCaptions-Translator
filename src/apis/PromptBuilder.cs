using System.Text;
using System.Text.RegularExpressions;

using LiveCaptionsTranslator.models;
using LiveCaptionsTranslator.utils;

namespace LiveCaptionsTranslator.apis
{
    /// <summary>
    /// Everything a language model needs to know to translate one sentence.
    /// </summary>
    public sealed record PromptRequest(string Prompt, string Language, string Text)
    {
        // The oldest sentence first.
        public IReadOnlyList<(string source, string translation)> Contexts { get; init; } = [];
        public IReadOnlyList<GlossaryTerm> Terms { get; init; } = [];
        // Set for the second attempt, after the model has answered in the source language.
        public bool Insist { get; init; } = false;
    }

    public static partial class PromptBuilder
    {
        /// <summary>
        /// Fills in the prompt. `{0}` or `{language}` is the target language, `{text}` the sentence.
        /// Unlike `string.Format`, other braces are left alone instead of failing every translation.
        /// </summary>
        public static string FormatPrompt(string prompt, string language, string text)
        {
            return Placeholder().Replace(prompt, match => match.Value.ToLowerInvariant() switch
            {
                "{{" => "{",
                "}}" => "}",
                "{text}" => text,
                _ => language
            });
        }

        public static string BuildSystemPrompt(PromptRequest request)
        {
            var system = new StringBuilder(FormatPrompt(request.Prompt, request.Language, request.Text));
            if (request.Terms.Count > 0)
            {
                system.Append("\n\nUse these translations for the terms in the sentence:");
                foreach (var term in request.Terms)
                    system.Append($"\n- {string.Join(" / ", term.Sources)} = {term.Translation}");
            }
            if (request.Insist)
                system.Append($"\n\nThe answer must be written in {request.Language}. " +
                              $"Do not repeat the sentence in its original language.");
            return system.ToString();
        }

        public static List<BaseLLMConfig.Message> BuildMessages(PromptRequest request)
        {
            var messages = new List<BaseLLMConfig.Message>
            {
                new() { role = "system", content = BuildSystemPrompt(request) }
            };
            foreach (var (source, translation) in request.Contexts)
            {
                messages.Add(new() { role = "user", content = Enclose(source) });
                messages.Add(new() { role = "assistant", content = translation });
            }
            messages.Add(new() { role = "user", content = Enclose(request.Text) });
            return messages;
        }

        public static string Enclose(string text) => $"🔤 {text} 🔤";

        [GeneratedRegex(@"\{\{|\}\}|\{(?:0|language|text)\}", RegexOptions.IgnoreCase)]
        private static partial Regex Placeholder();
    }
}
