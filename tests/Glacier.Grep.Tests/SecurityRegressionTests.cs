using System.Text;
using System.Text.Json;
using Glacier.Grep.Host.Mcp;

namespace Glacier.Grep.Tests;

public sealed class SecurityRegressionTests : IDisposable
{
    private readonly string _tempRoot;

    public SecurityRegressionTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"glacier_grep_sec_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, recursive: true);
        }
        catch { }
    }

    [Fact]
    public async Task McpServer_SearchGrep_ConfinesPathToAllowedRoot()
    {
        string workspace = Path.Combine(_tempRoot, "ws");
        string outside = Path.Combine(_tempRoot, "outside");
        Directory.CreateDirectory(workspace);
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(workspace, "ok.txt"), "ALLOWED_NEEDLE\n");
        File.WriteAllText(Path.Combine(outside, "secret.txt"), "SECRET_NEEDLE\n");

        string outsideEscaped = outside.Replace("\\", "\\\\");
        string reqJson =
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"search_grep\",\"arguments\":{\"query\":\"SECRET_NEEDLE\",\"path\":\""
            + outsideEscaped
            + "\"}}}\n";

        using var input = new MemoryStream(Encoding.UTF8.GetBytes(reqJson));
        using var output = new MemoryStream();
        var server = new McpServer(input, output, workspace);
        await server.RunAsync();

        string respText = Encoding.UTF8.GetString(output.ToArray());
        using JsonDocument doc = JsonDocument.Parse(respText);
        Assert.True(doc.RootElement.TryGetProperty("error", out JsonElement err));
        Assert.Equal(-32602, err.GetProperty("code").GetInt32());
        Assert.DoesNotContain("SECRET_NEEDLE", respText);

        // Relative escape also blocked
        string relReq =
            """{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"search_grep","arguments":{"query":"SECRET_NEEDLE","path":"../outside"}}}""" + "\n";
        using var input2 = new MemoryStream(Encoding.UTF8.GetBytes(relReq));
        using var output2 = new MemoryStream();
        var server2 = new McpServer(input2, output2, workspace);
        await server2.RunAsync();
        using JsonDocument doc2 = JsonDocument.Parse(Encoding.UTF8.GetString(output2.ToArray()));
        Assert.Equal(-32602, doc2.RootElement.GetProperty("error").GetProperty("code").GetInt32());

        // Allowed path inside root succeeds
        string okReq =
            """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"search_grep","arguments":{"query":"ALLOWED_NEEDLE"}}}""" + "\n";
        using var input3 = new MemoryStream(Encoding.UTF8.GetBytes(okReq));
        using var output3 = new MemoryStream();
        var server3 = new McpServer(input3, output3, workspace);
        await server3.RunAsync();
        string resp3 = Encoding.UTF8.GetString(output3.ToArray());
        Assert.Contains("ALLOWED_NEEDLE", resp3);
    }

    [Fact]
    public async Task SearchEngine_NonAsciiCaseInsensitiveLiteral_MatchesMixedCase()
    {
        string file = Path.Combine(_tempRoot, "unicode.txt");
        File.WriteAllText(file, "Morning CAFÉ visit\nEvening über trip\n", Encoding.UTF8);

        var engine = new SearchEngine(_tempRoot);
        List<SearchResult> cafeResults = await engine.SearchAsync("café", isRegex: false, caseSensitive: false);
        Assert.Single(cafeResults);
        Assert.Contains("CAFÉ", cafeResults[0].MatchContent);

        List<SearchResult> uberResults = await engine.SearchAsync("ÜBER", isRegex: false, caseSensitive: false);
        Assert.Single(uberResults);
        Assert.Contains("über", uberResults[0].MatchContent);
    }

    [Fact]
    public void GitIgnoreFile_DoesNotMatchSiblingDirectoryWithSharedPrefix()
    {
        var ignore = new GitIgnoreFile("/tmp/repo", ["*.secret", "secret.txt"]);
        Assert.True(ignore.IsIgnored("/tmp/repo/secret.txt", isDirectory: false));
        Assert.Null(ignore.IsIgnored("/tmp/repo2/secret.txt", isDirectory: false));
        Assert.Null(ignore.IsIgnored("/tmp/repo-extra/a.secret", isDirectory: false));
    }

    [Fact]
    public void DirectoryTraverser_ResolvePathSymlinksRootDown_HandlesVolumeRootSafely()
    {
        string root = Path.GetPathRoot(Path.GetFullPath(_tempRoot))!;
        string resolvedRoot = DirectoryTraverser.ResolvePathSymlinksRootDown(root);
        Assert.Equal(root, resolvedRoot);

        string resolvedTemp = DirectoryTraverser.ResolvePathSymlinksRootDown(Path.GetFullPath(_tempRoot));
        Assert.False(string.IsNullOrWhiteSpace(resolvedTemp));
    }

    [Fact]
    public async Task SearchEngine_OutOfTreeSymlink_IsBlocked()
    {
        string workspace = Path.Combine(_tempRoot, "sym_ws");
        string outside = Path.Combine(_tempRoot, "sym_out");
        Directory.CreateDirectory(workspace);
        Directory.CreateDirectory(outside);
        string target = Path.Combine(outside, "outside.txt");
        File.WriteAllText(target, "OUTSIDE_SECRET_TOKEN\n");

        string link = Path.Combine(workspace, "escape_link.txt");
        try
        {
            File.CreateSymbolicLink(link, target);
        }
        catch (IOException) { return; }
        catch (UnauthorizedAccessException) { return; }

        var engine = new SearchEngine(workspace);
        List<SearchResult> results = await engine.SearchAsync("OUTSIDE_SECRET_TOKEN");
        Assert.Empty(results);
    }

    [Fact]
    public async Task SearchEngine_OutOfTreeDirectorySymlink_IsBlocked()
    {
        string workspace = Path.Combine(_tempRoot, "dirsym_ws");
        string outsideDir = Path.Combine(_tempRoot, "dirsym_out");
        Directory.CreateDirectory(workspace);
        Directory.CreateDirectory(outsideDir);
        File.WriteAllText(Path.Combine(outsideDir, "nested.txt"), "OUTSIDE_DIR_SECRET\n");

        string dirLink = Path.Combine(workspace, "escape_dir");
        try
        {
            Directory.CreateSymbolicLink(dirLink, outsideDir);
        }
        catch (IOException) { return; }
        catch (UnauthorizedAccessException) { return; }

        var engine = new SearchEngine(workspace);
        List<SearchResult> results = await engine.SearchAsync("OUTSIDE_DIR_SECRET");
        Assert.Empty(results);
    }
}
