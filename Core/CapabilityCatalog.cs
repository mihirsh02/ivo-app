using System.Text.Json;

namespace Ivo;

// A read-only projection over the existing capability owners. It is deliberately metadata-only:
// models, skills, plugins, MCP servers, agents, CLI tools and integrations keep their own lifecycles.
public enum CapabilityKind { Model, Voice, Plugin, Integration, Skill, McpServer, Agent, CliTool, Utility }

public sealed record CapabilityItem(
    string Id,
    string Name,
    CapabilityKind Kind,
    string Description = "",
    string Publisher = "Ivo",
    bool Local = true,
    bool Installed = true,
    bool Enabled = true,
    IReadOnlyList<string>? Capabilities = null,
    IReadOnlyList<string>? Permissions = null);

public sealed record CapabilityQuery(
    string Text = "",
    CapabilityKind? Kind = null,
    bool? Local = null,
    bool? Installed = null);

public static class CapabilityCatalog
{
    // Curated capability categories describe real ways Ivo can use models today. These are discovery
    // entries, not claims that a model is installed or a provider account is configured.
    public static IReadOnlyList<CapabilityItem> ModelCategories { get; } =
    [
        new("category:model-chat", "Chat & writing models", CapabilityKind.Model, "General conversation, reasoning, writing, and summarization. Configure a provider in Settings → API keys, or browse local GGUF models.", "Ivo", false, false, false, ["chat", "reasoning", "writing"], ["network"]),
        new("category:model-code", "Coding models", CapabilityKind.Model, "Models specialized for code generation, explanation, and debugging. Available through configured cloud providers or local GGUF models.", "Ivo", false, false, false, ["coding", "debugging"], ["network"]),
        new("category:model-embedding", "Embedding models", CapabilityKind.Model, "Turn text into vectors for semantic search and knowledge retrieval. Ivo supports compatible OpenAI-style and Google embedding APIs.", "Ivo", false, false, false, ["embeddings", "knowledge", "semantic-search"], ["network"]),
        new("category:model-vision", "Vision models", CapabilityKind.Model, "Analyze images where the selected provider/model API supports image input. Provider/model support varies.", "Ivo", false, false, false, ["vision", "image-input"], ["network"]),
        new("category:model-audio", "Audio & transcription models", CapabilityKind.Model, "Speech recognition and audio-capable models available through compatible configured providers.", "Ivo", false, false, false, ["audio", "transcription"], ["network"]),
        new("category:model-image-generation", "Image generation models", CapabilityKind.Model, "Generate images with a compatible provider or a local image-generation runtime. Ivo does not yet install image-generation runtimes from this catalog.", "Ivo", false, false, false, ["image-generation", "text-to-image"], ["network"]),
        new("category:model-video", "Video models", CapabilityKind.Model, "Video generation and understanding APIs vary by provider; check the provider's model documentation before selecting one.", "Ivo", false, false, false, ["video-generation", "video-understanding"], ["network"]),
        new("category:model-reranking", "Reranking models", CapabilityKind.Model, "Reorder search results by relevance for retrieval-augmented workflows. Provider and API support varies.", "Ivo", false, false, false, ["reranking", "search"], ["network"]),
        new("category:model-local", "Local models & runtimes", CapabilityKind.Model, "Run compatible models on this PC through Ivo's GGUF runtime, Ollama, or another configured local OpenAI-compatible server.", "Ivo", true, false, false, ["local-inference", "privacy"], []),
    ];

    static readonly CapabilityItem[] GettingStarted =
    [
        new("guide:skills", "Community skills", CapabilityKind.Skill, "Browse skills from your configured GitHub sources. Review each skill before trusting it.", "Ivo", false, false, false, ["instructions", "community"], ["read-files"]),
        new("guide:plugins", "Local plugins", CapabilityKind.Plugin, "Add a plugin folder with plugin.json to give Ivo a tool or panel. Plugins can run local commands, so inspect them before use.", "Ivo", true, false, false, ["tools", "panels"], ["process", "filesystem"]),
        new("guide:mcp", "MCP servers & APIs", CapabilityKind.McpServer, "Connect a local or remote Model Context Protocol server from Settings → Tools (MCP). Ivo asks before starting a newly configured server.", "Ivo", false, false, false, ["MCP", "tools", "APIs"], ["network", "process"]),
        new("guide:agents", "Specialist agents", CapabilityKind.Agent, "Create a Markdown agent profile in Settings → Agents. Agents inherit the chat's model and permission boundaries.", "Ivo", true, false, false, ["delegation", "specialists"], ["workspace"]),
        new("guide:workflows", "Task workflows", CapabilityKind.Utility, "Use Planner and scheduled tasks for repeatable workflows, reminders, and daily briefings.", "Ivo", true, false, false, ["planner", "automation"], []),
        new("guide:cli", "AI command-line tools", CapabilityKind.CliTool, "Connect supported command-line assistants in Settings → CLI tools. Ivo uses their own sign-in and model choice.", "Ivo", true, false, false, ["CLI", "coding"], ["process"]),
    ];

    public static IReadOnlyList<CapabilityItem> Build(Settings settings, IEnumerable<CapabilityItem>? additional = null)
    {
        var items = new List<CapabilityItem>();
        foreach (var provider in settings.Providers)
        {
            var local = provider.Kind is "llama" or "ollama" || Redact.IsLocal(provider.BaseUrl);
            foreach (var model in settings.Models.Keys.Where(k => k.StartsWith(provider.Name + "/", StringComparison.OrdinalIgnoreCase)))
            {
                var id = model[(provider.Name.Length + 1)..];
                items.Add(new($"model:{provider.Name}/{id}", id, CapabilityKind.Model, provider.Kind, provider.Name, local,
                    true, true, [provider.Kind], local ? [] : ["network"]));
            }
        }
        // The local Smarter Chat model picker is an actual installable catalogue owned by IvoModel.
        foreach (var offer in IvoModel.Catalog)
        {
            var installed = System.IO.File.Exists(System.IO.Path.Combine(IvoModel.Dir, offer.File));
            items.Add(new($"ivo-model:{offer.File}", offer.Name, CapabilityKind.Model, offer.About, "Hugging Face · bartowski",
                true, installed, installed, ["chat", offer.Name.Contains("Coder", StringComparison.OrdinalIgnoreCase) ? "coding" : "general"], []));
        }
        foreach (var pack in Voice.Packs)
        {
            var installed = Voice.Has(pack);
            items.Add(new($"voice-pack:{pack.Folder}", $"Kokoro · {pack.Name}", CapabilityKind.Voice,
                $"Offline natural speech · {pack.Note} · {pack.Mb:0} MB", "Kokoro / Ivo", true, installed, installed,
                ["text-to-speech", "offline", "multilingual"], []));
        }
        items.AddRange(ModelCategories);
        items.AddRange(GettingStarted);
        foreach (var service in Connections.All)
        {
            var installed = Connections.Connected(service);
            items.Add(new($"connection:{service.Id}", service.Name, CapabilityKind.Integration,
                installed ? "Connected account" : service.TokenHelp, service.Name, false, installed, installed,
                ["API", "account"], ["network"]));
        }
        foreach (var skill in Skills.All())
            items.Add(new($"skill:{skill.Name}", skill.Name, CapabilityKind.Skill, skill.Description, skill.Origin, true, true,
                !Skills.Disabled.Contains(skill.Name), ["instructions"], ["read-files"]));
        foreach (var plugin in Plugins.All())
            items.Add(new($"plugin:{plugin.Name}", plugin.Name, CapabilityKind.Plugin, plugin.Description, "Unknown", true, true,
                plugin.Error == null, ["tools"], ["process", "filesystem"]));
        foreach (var server in Mcp.Servers)
            items.Add(new($"mcp:{server.Name}", server.Name, CapabilityKind.McpServer, server.Status, "Unknown", false, true,
                server.Ready, ["tools"], ["network"]));
        foreach (var agent in Subagents.All())
            items.Add(new($"agent:{agent.Name}", agent.Name, CapabilityKind.Agent, agent.Description, "Ivo", true, true, true,
                ["delegation"], agent.ReadOnly ? [] : ["workspace"]));
        foreach (var cli in Cli.Adapters)
        {
            var installed = settings.Providers.Any(p => p.Kind == "cli" && p.BaseUrl.StartsWith($"cli:{cli.Command}", StringComparison.OrdinalIgnoreCase));
            items.Add(new($"cli:{cli.Command}", cli.Display, CapabilityKind.CliTool,
                installed ? "Connected command-line assistant" : "Supported command-line assistant · connect it in Settings → CLI tools",
                "Ivo", true, installed, installed, ["cli", "coding"], ["process"]));
        }
        if (additional != null) items.AddRange(additional);
        return items.GroupBy(x => x.Id, StringComparer.OrdinalIgnoreCase).Select(x => x.First()).OrderBy(x => x.Kind).ThenBy(x => x.Name).ToList();
    }

    public static IReadOnlyList<CapabilityItem> Search(IEnumerable<CapabilityItem> items, CapabilityQuery query)
    {
        var text = query.Text.Trim();
        return items.Where(x => (!query.Kind.HasValue || x.Kind == query.Kind) &&
            (!query.Local.HasValue || x.Local == query.Local) && (!query.Installed.HasValue || x.Installed == query.Installed) &&
            (text == "" || $"{x.Name} {x.Description} {x.Publisher} {string.Join(' ', x.Capabilities ?? [])}"
                .Contains(text, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // Capability filtering uses only declared metadata. Unknown support is never inferred from a provider name.
    public static bool MatchesCapabilities(CapabilityItem item, IEnumerable<string> required)
    {
        var known = item.Capabilities ?? [];
        foreach (var capability in required)
        {
            var match = capability switch
            {
                "Chat & Reasoning" => Has("chat", "reasoning", "general"),
                "Coding" => Has("coding", "code-generation", "code-assistance"),
                "Embeddings" => Has("embedding", "embeddings"),
                "Vision" => Has("vision", "image-input"),
                "Audio Understanding" => Has("audio-understanding", "transcription", "speech-recognition"),
                "Speech Generation" => Has("speech", "text-to-speech"),
                "Image Generation" => Has("image-generation", "text-to-image"),
                "Image Editing" => Has("image-edit"),
                "Video Generation" => Has("video-generation"),
                "Video Understanding" => Has("video-understanding"),
                "Reranking" => Has("rerank"),
                "Audio Generation" => Has("audio-generation"),
                "Multimodal" => Has("multimodal"),
                _ => false
            };
            if (!match) return false;
        }
        return true;

        bool Has(params string[] terms) => known.Any(value => terms.Any(term =>
            value.Equals(term, StringComparison.OrdinalIgnoreCase)
            || value.StartsWith(term + "-", StringComparison.OrdinalIgnoreCase)
            || value.EndsWith("-" + term, StringComparison.OrdinalIgnoreCase)));
    }

    public static string ToJson(IEnumerable<CapabilityItem> items) => JsonSerializer.Serialize(items);
}
