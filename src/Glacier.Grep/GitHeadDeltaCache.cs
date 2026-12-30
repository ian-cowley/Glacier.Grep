namespace Glacier.Grep;

using System;
using System.Collections.Concurrent;
using System.IO;

/// <summary>
/// Zero-spawn <c>.git/HEAD</c> + <c>packed-refs</c> cache invalidator for <c>Glacier.Grep</c>.
/// Computes a stable repository HEAD key without invoking <c>git</c> child processes.
/// </summary>
public sealed class GitHeadDeltaCache
{
    private readonly ConcurrentDictionary<string, string?> _repoHeads = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Returns <c>true</c> if the repository HEAD changed since the last observation (or was never seen),
    /// and updates the cached HEAD SHA.
    /// </summary>
    public bool TryCheckInvalidated(string repoRoot, out string? currentHeadSha, out string? previousHeadSha)
    {
        if (string.IsNullOrWhiteSpace(repoRoot))
            throw new ArgumentException("Repository root path must not be empty.", nameof(repoRoot));

        string fullRoot = Path.GetFullPath(repoRoot);
        currentHeadSha = ReadHeadCommitSha(fullRoot);
        bool hadPrevious = _repoHeads.TryGetValue(fullRoot, out previousHeadSha);
        _repoHeads[fullRoot] = currentHeadSha;
        return !hadPrevious || !string.Equals(previousHeadSha, currentHeadSha, StringComparison.OrdinalIgnoreCase);
    }

    public void Clear() => _repoHeads.Clear();

    public static string? ReadHeadCommitSha(string repoRoot)
    {
        string dotGit = Path.Combine(repoRoot, ".git");
        string? gitDir = null;
        if (Directory.Exists(dotGit))
        {
            gitDir = dotGit;
        }
        else if (File.Exists(dotGit))
        {
            string line = File.ReadAllText(dotGit).Trim();
            if (line.StartsWith("gitdir:", StringComparison.OrdinalIgnoreCase))
            {
                string target = line[7..].Trim();
                gitDir = Path.IsPathRooted(target) ? target : Path.GetFullPath(Path.Combine(repoRoot, target));
            }
        }

        if (gitDir is null)
            return null;

        string headPath = Path.Combine(gitDir, "HEAD");
        if (!File.Exists(headPath))
            return null;

        string head = File.ReadAllText(headPath).Trim();
        if (!head.StartsWith("ref:", StringComparison.OrdinalIgnoreCase))
            return head.Length >= 7 ? head : null;

        string refName = head[4..].Trim();
        string looseRef = Path.Combine(gitDir, refName.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(looseRef))
        {
            string sha = File.ReadAllText(looseRef).Trim();
            return sha.Length > 0 ? sha : null;
        }

        string packedRefs = Path.Combine(gitDir, "packed-refs");
        if (File.Exists(packedRefs))
        {
            foreach (string line in File.ReadLines(packedRefs))
            {
                if (line.Length == 0 || line[0] is '#' or '^')
                    continue;
                int sp = line.IndexOf(' ');
                if (sp > 0 && string.Equals(line[(sp + 1)..].Trim(), refName, StringComparison.Ordinal))
                    return line[..sp].Trim();
            }
        }

        return null;
    }
}
