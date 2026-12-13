# Glacier.Grep Benchmarks

All measurements below come from direct `Release` executions on this workstation against live workspace source trees.

## Hardware & Runtime Environment

- **CPU:** AMD Ryzen AI 9 HX 370 w/ Radeon 890M (12 physical cores, 24 logical threads, AVX-512)
- **Memory & OS:** 31 GB RAM, Windows 11 (`10.0.26300.0`)
- **Runtime:** `.NET 10.0.16` (`.NET SDK 11.0.101`, `Release`, `TieredPGO=true`, `ServerGarbageCollection=true`)

## Measured `SearchEngine.SearchAsync` Latency

Measured across `15–20` iterations after `3` warmup runs (`fileGlobs: ["*.cs"]`, `caseSensitive` enabled for literal scans, `RegexOptions.NonBacktracking` for regex scans):

| Query Mode | Target Tree | Matches | Mean Latency | Mean Allocated |
| :--- | :--- | ---: | ---: | ---: |
| Literal `"SearchEngine"` | `Glacier.Grep/src` (`*.cs`) | `7` | `0.811 ms` | `6,994 B` |
| Regex `public\s+class\s+\w+` | `Glacier.Grep/src` (`*.cs`) | `6` | `4.487 ms` | `1,335,402 B` |
| Literal `"Vector256"` | `Glacier.Polaris/src` (`*.cs`) | `324` | `2.466 ms` | `7,034 B` |

Literal UTF-8 scans avoid full file UTF-16 string allocation and only materialize matched lines and requested context slices.

## Reproduce Locally

Run a CLI search or the full test suite in `Release`:

```bash
dotnet run --project src/Glacier.Grep.Host/Glacier.Grep.Host.csproj -c Release -- "SearchEngine" -d ./src -g "*.cs" -s
dotnet test Glacier.Grep.slnx -c Release
```
