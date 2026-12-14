![Glacier.Grep Banner](assets/banner.jpg)

# Glacier.Grep

[![CI](https://github.com/ian-cowley/Glacier.Grep/actions/workflows/publish-nuget.yml/badge.svg)](https://github.com/ian-cowley/Glacier.Grep/actions/workflows/publish-nuget.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-0891b2.svg)](LICENSE)
[![.NET 10+](https://img.shields.io/badge/.NET-10%2B-512bd4.svg)](https://dotnet.microsoft.com/)
[![Native AOT](https://img.shields.io/badge/Native%20AOT-Ready-brightgreen.svg)](https://learn.microsoft.com/dotnet/core/deploying/native-aot/)
[![Website](https://img.shields.io/badge/Website-glaciersoftware.dev-06b6d4.svg)](https://glaciersoftware.dev/)
[![Glacier Ecosystem](https://img.shields.io/badge/Glacier-Ecosystem-0891b2.svg)](https://github.com/ian-cowley/Glacier.Ecosystem)

`Glacier.Grep` is a .NET 10+ file search library, CLI tool, and Native AOT Model Context Protocol (MCP) server built to scan large codebases fast—whether embedded in your application or wired straight to an AI coding agent over stdio JSON-RPC.

During traversal, `DirectoryTraverser` and `GitIgnoreCompiler` prune `.gitignore`, `.ignore`, `.rgignore`, and build artifacts on `stackalloc char` spans before opening file handles. A bounded `Channel<FileSearchTask>` feeds worker tasks across `RandomAccess` pooled buffers (`< 1 MB`) or sliding UTF-8-aligned `MemoryMappedFile` views (`>= 1 MB`), while `RegexPatternClassifier` lowers common regex shapes into `Vector128`/`Vector256` SIMD scanners and runs general patterns through `RegexOptions.NonBacktracking`.

![Glacier.Grep Overview](assets/overview.jpg)

## Quick Start

Install the library from NuGet:

```bash
dotnet add package Glacier.Grep
```

Run an embedded C# search across `.cs` files with 2 context lines, or invoke the CLI and MCP host from source:

```csharp
using Glacier.Grep;

var engine = new SearchEngine("./my-workspace");

List<SearchResult> results = await engine.SearchAsync(
    query: "MemoryMappedFile",
    isRegex: false,
    caseSensitive: true,
    contextLines: 2,
    fileGlobs: ["*.cs"]);

foreach (SearchResult match in results)
{
    Console.WriteLine($"{match.FilePath}:{match.LineNumber}: {match.MatchContent}");
}
```

```bash
# Run CLI search with 2 context lines
dotnet run --project src/Glacier.Grep.Host/Glacier.Grep.Host.csproj -c Release -- "SearchEngine" -d ./src -g "*.cs" -c 2

# Launch stdio JSON-RPC MCP server (--mcp or zero arguments)
dotnet run --project src/Glacier.Grep.Host/Glacier.Grep.Host.csproj -c Release -- --mcp
```

## Key Capabilities

| Area | What It Provides | Mechanics |
| :--- | :--- | :--- |
| **Ignore-Aware Traversal** | Honors `.gitignore`, `.ignore`, `.rgignore`, and skips `.git`, `bin`, `obj`, `node_modules` | `FileSystemEnumerable<FileSearchTask>` + `stackalloc` normalization |
| **SIMD & Linear-Time Regex** | Literal, glob-filtered, anchored, case-sensitive/insensitive, inverted (`-v`), and regex search | Lowers common regex patterns to UTF-8 SIMD; falls back to `NonBacktracking` |
| **Hybrid Chunked I/O** | Handles tiny configs through multi-gigabyte logs without splitting lines | `RandomAccess` (`< 1 MB`) and sliding `MemoryMappedFile` views with overlap |
| **Native AOT MCP Host** | Exposes `search_grep` over stdio JSON-RPC (`Glacier.Grep.Host`) | `IsAotCompatible=true`, `EnableTrimAnalyzer=true`, zero reflection |

## Benchmarks

Measured in `Release` on Windows 11 (`.NET 10.0.16`, AMD Ryzen AI 9 HX 370):

| Query Mode | Target Tree | Matches | Mean Latency | Mean Allocated |
| :--- | :--- | ---: | ---: | ---: |
| Literal `"SearchEngine"` | `Glacier.Grep/src` (`*.cs`) | `7` | `0.811 ms` | `6,994 B` |
| Regex `public\s+class\s+\w+` | `Glacier.Grep/src` (`*.cs`) | `6` | `4.487 ms` | `1,335,402 B` |
| Literal `"Vector256"` | `Glacier.Polaris/src` (`*.cs`) | `324` | `2.466 ms` | `7,034 B` |

See [Benchmarks](docs/benchmarks.md) for reproduction commands.

## Go Deeper

- [Tutorial 01: Getting Started](docs/tutorials/01_getting_started.md) — search a workspace from C# and connect `Glacier.Grep.Host` as an MCP tool
- [User Manual](docs/manual.md) — CLI flags, `SearchEngine` / `SearchResult` API, ignore rules, and binary file guards
- [Architecture](docs/architecture.md) — bounded channel pipeline, `HybridIoDispatcher` framing, and `RegexPatternClassifier`
- [MCP Server Setup](docs/mcp.md), [Benchmarks](docs/benchmarks.md), and [Changelog](CHANGELOG.md) — MCP schema, measured timings, and release history

## Part of the Glacier Ecosystem

`Glacier.Grep` pairs with local code-intelligence, document parsing, and agent runtime tools in the [Glacier Ecosystem](https://github.com/ian-cowley/Glacier.Ecosystem):

- [Glacier.DocTree](https://github.com/ian-cowley/Glacier.DocTree) — hierarchical Markdown AST parser and `.gdoc` structural chunker
- [Glacier.Agent](https://github.com/ian-cowley/Glacier.Agent) — autonomous agent runtime with OS sandbox and MCP tool transport
- [Glacier.Cli](https://github.com/ian-cowley/Glacier.Cli) — unified command-line workbench for local Glacier tools
- [Glacier.Studio](https://github.com/ian-cowley/Glacier.Studio) — Photino.Blazor desktop IDE integrating workspace search and agents

## Credits & Support

Created by **Ian Cowley** — **[Glacier Software](https://glaciersoftware.dev/)** · MIT License ([LICENSE](LICENSE))  
Developed with Antigravity (Google DeepMind) and Claude.

- **Website & Docs:** [glaciersoftware.dev](https://glaciersoftware.dev/)
- **All Repositories:** [github.com/ian-cowley](https://github.com/ian-cowley)
- **GitHub Sponsors:** [github.com/sponsors/ian-cowley](https://github.com/sponsors/ian-cowley)
- **Buy Me a Coffee:** [buymeacoffee.com/glaciersoftware](https://buymeacoffee.com/glaciersoftware)
