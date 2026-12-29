using Knowledge.Domain.Models;
using ModelContextProtocol.Protocol;
using RAG_API.Agents;
using RAG_API.Infrastructure;
using RAG_API.Models;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RAG_API.Services;

/// <summary>Retrieval-augmented answers: search first, then answer from the sources only.</summary>
public sealed class AnswerService(McpClientFactory mcpFactory, RagAgents agents)
{
    private const int TopChunks = 5;

    /// <summary>Guardrail: a chunk the semantic ranker scores below this (the scale is 0 to 4) is too weak to answer from.</summary>
    private const double MinRerankerScore = 1.0;

    public const string NotFound = "I couldn't find that in the documents.";

    // A follow-up like "and after five years?" means nothing to a search engine: the model rewrites it, using the history.
    public async Task<string> StandaloneQuestionAsync(ChatRequest request, CancellationToken ct)
    {
        if (request.History is not { Count: > 0 } history) return request.Message;

        var conversation = string.Join("\n", history.TakeLast(6)
            .Select(turn => $"{turn.Role}: {turn.Text[..Math.Min(turn.Text.Length, 400)]}"));

        var response = await agents.Rewriter.RunAsync(
            $"Conversation:\n{conversation}\n\nLast question: {request.Message}", cancellationToken: ct);

        return response.Text.Trim();
    }

    /// <summary>Finds the best chunks and builds the grounded prompt. No prompt means nothing good enough was found.</summary>
    public async Task<(string? Prompt, IReadOnlyList<Citation> Citations)> PrepareAsync(string question, CancellationToken ct)
    {
        await using var mcpClient = await mcpFactory.CreateForCurrentUserAsync(ct);

        var result = await mcpClient.CallToolAsync(
            "SearchKnowledge",
            new Dictionary<string, object?>
            {
                ["question"] = question,
                ["top"] = TopChunks,
                ["mode"] = "semantic"
            },
            cancellationToken: ct);

        if (result.IsError == true) return (null, []);

        var jsonText = result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text;
        if (string.IsNullOrWhiteSpace(jsonText)) return (null, []);

        var found = JsonSerializer.Deserialize<List<SearchHit>>(jsonText, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? [];

        var hits = found.Where(hit => hit.RerankerScore >= MinRerankerScore).ToList();
        if (hits.Count == 0) return (null, []);

        var citations = hits
            .Select((hit, i) => new Citation(i + 1, hit.FileName, Shorten(hit.Content)))
            .ToList();

        var sources = string.Join("\n\n", hits.Select((hit, i) => $"[{i + 1}] {hit.FileName}\n{hit.Content}"));
        return ($"Sources:\n{sources}\n\nQuestion: {question}", citations);
    }

    public async Task<AskResponse> AskAsync(string question, CancellationToken ct)
    {
        var (prompt, citations) = await PrepareAsync(question, ct);
        if (prompt is null) return new AskResponse(NotFound, []);

        var response = await agents.Grounded.RunAsync(prompt, cancellationToken: ct);
        return new AskResponse(response.Text, CitedBy(response.Text, citations));
    }

    /// <summary>Keeps only the sources the answer cites, like [1] or [2].</summary>
    public static IReadOnlyList<Citation> CitedBy(string answer, IReadOnlyList<Citation> citations)
    {
        var cited = Regex.Matches(answer, @"\[(\d+)\]").Select(m => int.Parse(m.Groups[1].Value)).ToHashSet();
        return citations.Where(c => cited.Contains(c.Number)).ToList();
    }

    private static string Shorten(string text) => text.Length <= 160 ? text : text[..160] + "…";
}
