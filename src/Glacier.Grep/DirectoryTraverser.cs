using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;

namespace Glacier.Grep
{
    /// <summary>
    /// Custom high-performance directory traverser utilizing FileSystemEnumerable
    /// to achieve stack-allocated, zero-allocation directory pruning.
    /// Supports .gitignore, .ignore, and .rgignore files, recursion depth, and hidden file inclusion.
    /// </summary>
    public class DirectoryTraverser
    {
        private readonly string _rootDir;
        private readonly string _canonicalRootWithSep;
        private readonly bool _searchHidden;
        private readonly int? _maxDepth;
        private readonly Dictionary<string, List<GitIgnoreFile>> _ignoreFileCache = new(StringComparer.OrdinalIgnoreCase);
        private string? _cachedDir;
        private List<GitIgnoreFile>? _cachedIgnoreFiles;

        public DirectoryTraverser(string rootDir, bool searchHidden = false, int? maxDepth = null)
        {
            string fullRoot = Path.GetFullPath(rootDir);
            string canonicalRoot = ResolvePathSymlinksRootDown(fullRoot);
            _canonicalRootWithSep = canonicalRoot.EndsWith(Path.DirectorySeparatorChar)
                ? canonicalRoot
                : canonicalRoot + Path.DirectorySeparatorChar;
            _rootDir = fullRoot.Replace('\\', '/');
            _searchHidden = searchHidden;
            _maxDepth = maxDepth;
            LoadDirectoryIgnoreFiles(_rootDir);
        }

        /// <summary>
        /// Resolves symlinks segment-by-segment from the volume root downward without ever invoking
        /// <c>ResolveLinkTarget</c> on a Windows volume root (e.g. <c>C:\</c>) or Unix root (<c>/</c>).
        /// </summary>
        public static bool TryResolvePathSymlinksRootDown(string fullPath, out string resolvedPath)
        {
            resolvedPath = string.Empty;
            string? root = Path.GetPathRoot(fullPath);
            if (string.IsNullOrEmpty(root))
            {
                resolvedPath = fullPath;
                return true;
            }

            string remainder = fullPath[root.Length..];
            if (string.IsNullOrEmpty(remainder))
            {
                resolvedPath = root;
                return true;
            }

            string current = root;
            string[] segments = remainder.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
            foreach (string segment in segments)
            {
                string candidate = Path.Combine(current, segment);
                try
                {
                    if (Directory.Exists(candidate))
                    {
                        var di = new DirectoryInfo(candidate);
                        if ((di.Attributes & FileAttributes.ReparsePoint) != 0)
                        {
                            FileSystemInfo? target = di.ResolveLinkTarget(returnFinalTarget: true);
                            if (target is null)
                                return false;
                            candidate = target.FullName;
                        }
                    }
                    else if (File.Exists(candidate))
                    {
                        var fi = new FileInfo(candidate);
                        if ((fi.Attributes & FileAttributes.ReparsePoint) != 0)
                        {
                            FileSystemInfo? target = fi.ResolveLinkTarget(returnFinalTarget: true);
                            if (target is null)
                                return false;
                            candidate = target.FullName;
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Fail closed on ELOOP, broken targets, or unreadable reparse points.
                    return false;
                }
                current = candidate;
            }

            resolvedPath = Path.GetFullPath(current);
            return true;
        }

        public static string ResolvePathSymlinksRootDown(string fullPath) =>
            TryResolvePathSymlinksRootDown(fullPath, out string resolved)
                ? resolved
                : throw new IOException($"Could not safely resolve symbolic links in path '{fullPath}'.");

        private bool IsTargetInsideRoot(string entryFullPath)
        {
            if (!TryResolvePathSymlinksRootDown(entryFullPath, out string canonical))
                return false;

            StringComparison cmp = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            string canonicalRootNoSep = _canonicalRootWithSep.Length > 1
                ? _canonicalRootWithSep.TrimEnd(Path.DirectorySeparatorChar)
                : _canonicalRootWithSep;
            return canonical.Equals(canonicalRootNoSep, cmp) || canonical.StartsWith(_canonicalRootWithSep, cmp);
        }

        private void LoadDirectoryIgnoreFiles(string dirPath)
        {
            var list = new List<GitIgnoreFile>();
            string[] ignoreNames = { ".gitignore", ".ignore", ".rgignore" };
            foreach (var name in ignoreNames)
            {
                string path = Path.Combine(dirPath, name);
                if (File.Exists(path))
                {
                    try
                    {
                        string[] lines = File.ReadAllLines(path);
                        list.Add(new GitIgnoreFile(dirPath, lines));
                    }
                    catch { /* Ignore read errors */ }
                }
            }
            if (list.Count > 0)
            {
                _ignoreFileCache[dirPath] = list;
            }
        }

        /// <summary>
        /// Enumerates the directory searching for files that match gitignore criteria.
        /// </summary>
        public IEnumerable<FileSearchTask> EnumerateFiles()
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = _searchHidden ? FileAttributes.System : (FileAttributes.System | FileAttributes.Hidden),
                MatchType = MatchType.Simple,
                ReturnSpecialDirectories = false
            };

            var enumerable = new FileSystemEnumerable<FileSearchTask>(
                _rootDir,
                (ref FileSystemEntry entry) => new FileSearchTask(
                    entry.ToFullPath(),
                    entry.Length
                ),
                options
            );

            enumerable.ShouldIncludePredicate = ShouldIncludeEntry;
            enumerable.ShouldRecursePredicate = ShouldRecurseEntry;

            return enumerable;
        }

        private bool ShouldIncludeEntry(ref FileSystemEntry entry)
        {
            if (entry.IsDirectory)
                return false;

            ReadOnlySpan<char> fileName = entry.FileName;

            // Fast stack-allocated filters for common noisy folders/files
            if (!_searchHidden && fileName.StartsWith('.'))
            {
                return false;
            }

            // Confine symlinks to the search root so out-of-tree links cannot escape.
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                if (!IsTargetInsideRoot(entry.ToFullPath()))
                    return false;
            }

            // Normalize path using stack-allocated span
            ReadOnlySpan<char> dir = entry.Directory;
            int totalLen = dir.Length + 1 + fileName.Length;
            char[]? rented = null;
            try
            {
                Span<char> pathBuffer = totalLen <= 1024 ? stackalloc char[1024] : (rented = System.Buffers.ArrayPool<char>.Shared.Rent(totalLen));
                Span<char> normalizedPath = pathBuffer.Slice(0, totalLen);

                dir.CopyTo(normalizedPath);
                normalizedPath[dir.Length] = '/';
                fileName.CopyTo(normalizedPath.Slice(dir.Length + 1));

                for (int i = 0; i < dir.Length; i++)
                {
                    if (normalizedPath[i] == '\\')
                    {
                        normalizedPath[i] = '/';
                    }
                }

                return !IsIgnored(normalizedPath, isDirectory: false);
            }
            finally
            {
                if (rented != null)
                {
                    System.Buffers.ArrayPool<char>.Shared.Return(rented);
                }
            }
        }

        private bool ShouldRecurseEntry(ref FileSystemEntry entry)
        {
            ReadOnlySpan<char> dirName = entry.FileName;

            if (!_searchHidden && dirName.StartsWith('.'))
            {
                return false;
            }
            else
            {
                // Always skip control and cache folders to prevent scanning huge databases
                if (dirName.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
                    dirName.Equals(".vs", StringComparison.OrdinalIgnoreCase) ||
                    dirName.Equals(".idea", StringComparison.OrdinalIgnoreCase) ||
                    dirName.Equals(".vscode", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            // Always skip build output/noisy folders
            if (dirName.Equals("bin", StringComparison.OrdinalIgnoreCase) ||
                dirName.Equals("obj", StringComparison.OrdinalIgnoreCase) ||
                dirName.Equals("node_modules", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // Confine symlinked directories to the search root so regular files inside them cannot escape.
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0 && !IsTargetInsideRoot(entry.ToFullPath()))
            {
                return false;
            }

            // Normalize path using stack-allocated span
            ReadOnlySpan<char> dir = entry.Directory;
            int totalLen = dir.Length + 1 + dirName.Length;
            char[]? rented = null;
            try
            {
                Span<char> pathBuffer = totalLen <= 1024 ? stackalloc char[1024] : (rented = System.Buffers.ArrayPool<char>.Shared.Rent(totalLen));
                Span<char> normalizedPath = pathBuffer.Slice(0, totalLen);

                dir.CopyTo(normalizedPath);
                normalizedPath[dir.Length] = '/';
                dirName.CopyTo(normalizedPath.Slice(dir.Length + 1));

                for (int i = 0; i < dir.Length; i++)
                {
                    if (normalizedPath[i] == '\\')
                    {
                        normalizedPath[i] = '/';
                    }
                }

                // Evaluate recursion depth
                if (_maxDepth.HasValue)
                {
                    int relStart = _rootDir.Length;
                    if (relStart < normalizedPath.Length && normalizedPath[relStart] == '/')
                        relStart++;

                    ReadOnlySpan<char> relPath = normalizedPath.Slice(relStart);
                    int depth = 0;
                    if (!relPath.IsEmpty)
                    {
                        depth = 1;
                        for (int i = 0; i < relPath.Length; i++)
                        {
                            if (relPath[i] == '/')
                                depth++;
                        }
                    }

                    if (depth > _maxDepth.Value)
                        return false;
                }

                // Evaluate ignore rules for this directory
                if (IsIgnored(normalizedPath, isDirectory: true))
                    return false;

                // Dynamically load nested ignore files in this directory
                string fullPath = normalizedPath.ToString();
                LoadDirectoryIgnoreFiles(fullPath);

                return true;
            }
            finally
            {
                if (rented != null)
                {
                    System.Buffers.ArrayPool<char>.Shared.Return(rented);
                }
            }
        }

        private static ReadOnlySpan<char> GetDirectoryPart(ReadOnlySpan<char> path)
        {
            int lastSlash = path.LastIndexOf('/');
            return lastSlash < 0 ? ReadOnlySpan<char>.Empty : path.Slice(0, lastSlash);
        }

        private List<GitIgnoreFile> GetIgnoreFilesForDirectory(ReadOnlySpan<char> dirSpan)
        {
            if (_cachedDir != null && dirSpan.Equals(_cachedDir, StringComparison.OrdinalIgnoreCase))
            {
                return _cachedIgnoreFiles!;
            }

            var list = new List<GitIgnoreFile>();
            var lookup = _ignoreFileCache.GetAlternateLookup<ReadOnlySpan<char>>();
            ReadOnlySpan<char> currentDir = dirSpan;

            while (!currentDir.IsEmpty)
            {
                if (lookup.TryGetValue(currentDir, out var dirIgnoreFiles))
                {
                    list.AddRange(dirIgnoreFiles);
                }

                if (currentDir.Equals(_rootDir, StringComparison.OrdinalIgnoreCase))
                    break;

                currentDir = GetDirectoryPart(currentDir);
            }

            _cachedDir = dirSpan.ToString();
            _cachedIgnoreFiles = list;
            return list;
        }

        private bool IsIgnored(ReadOnlySpan<char> normalizedPath, bool isDirectory)
        {
            ReadOnlySpan<char> dirSpan = isDirectory ? normalizedPath : GetDirectoryPart(normalizedPath);
            var ignoreFiles = GetIgnoreFilesForDirectory(dirSpan);

            foreach (var gitignore in ignoreFiles)
            {
                bool? ignored = gitignore.IsIgnoredNormalized(normalizedPath, isDirectory);
                if (ignored.HasValue)
                {
                    return ignored.Value;
                }
            }

            return false;
        }
    }
}
