namespace Glacier.Grep.Tests;

using System;
using System.IO;
using Glacier.Grep;
using Xunit;

public sealed class GitHeadDeltaCacheTests
{
    [Fact]
    public void TryCheckInvalidated_TracksDetachedAndBranchAndPackedRefs()
    {
        string dir = Path.Combine(Path.GetTempPath(), "glacier_grep_git_" + Guid.NewGuid().ToString("N"));
        string refsDir = Path.Combine(dir, ".git", "refs", "heads");
        Directory.CreateDirectory(refsDir);
        try
        {
            File.WriteAllText(Path.Combine(dir, ".git", "HEAD"), "ref: refs/heads/main\n");
            File.WriteAllText(Path.Combine(refsDir, "main"), "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\n");

            var cache = new GitHeadDeltaCache();
            Assert.True(cache.TryCheckInvalidated(dir, out string? h1, out string? p1));
            Assert.Null(p1);
            Assert.Equal("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", h1);

            Assert.False(cache.TryCheckInvalidated(dir, out string? h2, out _));
            Assert.Equal(h1, h2);

            File.WriteAllText(Path.Combine(dir, ".git", "HEAD"), "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb\n");
            Assert.True(cache.TryCheckInvalidated(dir, out string? h3, out string? p3));
            Assert.Equal(h1, p3);
            Assert.Equal("bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", h3);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
