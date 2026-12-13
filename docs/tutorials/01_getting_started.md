# Tutorial 01: Getting Started with Glacier.Grep

This tutorial gets you running fast file searches from C# using `SearchEngine` and from the terminal using `Glacier.Grep.Host`.

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)

## Step 1: Create a Project and Install Glacier.Grep

```bash
dotnet new console -n GrepQuickstart
cd GrepQuickstart
dotnet add package Glacier.Grep
```

If working from a local repository clone:

```bash
dotnet add reference ../Glacier.Grep/src/Glacier.Grep/Glacier.Grep.csproj
```

## Step 2: Run an Embedded Code Search

`SearchEngine` automatically respects `.gitignore`, `.ignore`, and `.rgignore` files in the target directory:

```csharp
using Glacier.Grep;

var engine = new SearchEngine(".");
List<SearchResult> matches = await engine.SearchAsync(
    query: "TODO|FIXME",
    isRegex: true,
    caseSensitive: false,
    contextLines: 1,
    fileGlobs: ["*.cs", "*.md"],
    maxDepth: 4);

foreach (SearchResult match in matches)
{
    Console.WriteLine($"{match.FilePath}:{match.LineNumber}: {match.MatchContent}");
}
```

Run `dotnet run -c Release` to scan your local directory.

## Step 3: Run the CLI and MCP Host

From the `Glacier.Grep` repository root, search directly with `Glacier.Grep.Host` or launch it in `--mcp` mode for AI coding clients:

```bash
# Literal case-sensitive search across C# sources
dotnet run --project src/Glacier.Grep.Host/Glacier.Grep.Host.csproj -c Release -- "SearchEngine" -d ./src -g "*.cs" -s -c 2

# Start stdio JSON-RPC MCP server mode
dotnet run --project src/Glacier.Grep.Host/Glacier.Grep.Host.csproj -c Release -- --mcp
```

Note that `-h` stands for `--hidden` (include dotfiles) rather than `--help`.

## Next Steps

- Read the [User Manual](../manual.md) for all CLI flags (`-r`, `-v`, `-t`, `-m`) and `SearchResult` properties.
- Configure AI assistants using the [MCP Server Setup](../mcp.md) guide.
- Check [Architecture](../architecture.md) to see how `HybridIoDispatcher` avoids splitting UTF-8 lines across memory-mapped chunk seams.
