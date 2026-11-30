using System;
using System.IO;
using System.Linq;
using LibGit2Sharp;
using LibGit2Sharp.Handlers;
using RepoWeaver.Models;
using RepoWeaver.Services;
using Xunit;

namespace RepoWeaver.Tests.Git;

/// <summary>
/// Remote sync tests against a real local bare repository acting as "origin".
/// The fixture mirrors production topology: a bare remote, a second clone that
/// advances the remote, and the working clone RepoWeaver operates on.
/// </summary>
public class RemoteSyncTests : IDisposable
{
    private string _root = null!;
    private readonly RepositoryService _service = new();

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    // ---------- fixture ----------

    /// <returns>(bare remote path, seed clone path, work clone path)</returns>
    private (string bare, string seed, string work) CreateFixture()
    {
        _root = Path.Combine(Path.GetTempPath(), "rwsync-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        var bare = Path.Combine(_root, "bare.git");
        var seed = Path.Combine(_root, "seed");
        var work = Path.Combine(_root, "work");

        Repository.Init(bare, isBare: true);
        // Point the bare HEAD at main so clones check out main.
        File.WriteAllText(Path.Combine(bare, "HEAD"), "ref: refs/heads/main\n");

        Repository.Init(seed);
        using (var s = new Repository(seed))
        {
            File.WriteAllText(Path.Combine(seed, "a.txt"), "one");
            Commands.Stage(s, "a.txt");
            s.Commit("init", Sig(), Sig());
            if (!s.Branches.Any(b => b.FriendlyName == "main")) s.CreateBranch("main");
            Commands.Checkout(s, "main");
            s.Network.Remotes.Add("origin", bare);
            s.Network.Push(s.Network.Remotes["origin"], "refs/heads/main:refs/heads/main", new PushOptions());
        }

        Repository.Clone(bare, work);
        return (bare, seed, work);
    }

    /// <summary>Commits and pushes a new change from the seed clone, moving the remote tip.</summary>
    private static void AdvanceRemote(string seed)
    {
        using var s = new Repository(seed);
        var fileName = "remote-" + Guid.NewGuid().ToString("N")[..6] + ".txt";
        File.WriteAllText(Path.Combine(seed, fileName), "x");
        Commands.Stage(s, fileName);
        s.Commit("remote change", Sig(), Sig());
        s.Network.Push(s.Network.Remotes["origin"], "refs/heads/main:refs/heads/main", new PushOptions());
    }

    private static ProjectModel Project(string folder, string url, bool autoFetch = true, bool autoPush = false) => new()
    {
        ProjectFolder = folder,
        EnableGit = true,
        RepositorySettings = new RepositorySettingsModel
        {
            Enabled = true,
            RepositoryUrl = url,
            DefaultBranch = "main",
            AutoFetch = autoFetch,
            AutoPush = autoPush,
        },
    };

    private static Signature Sig() => new("t", "t@l", DateTimeOffset.Now);

    // ---------- EnsureRemoteAsync ----------

    [Fact]
    public async Task EnsureRemote_CreatesOriginWhenMissing()
    {
        var root = Path.Combine(Path.GetTempPath(), "rwsync-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        _root = root;
        var repoPath = Path.Combine(root, "plain");
        Repository.Init(repoPath);
        using (var r = new Repository(repoPath))
        {
            File.WriteAllText(Path.Combine(repoPath, "a.txt"), "one");
            Commands.Stage(r, "a.txt");
            r.Commit("init", Sig(), Sig());
        }

        await _service.EnsureRemoteAsync(Project(repoPath, "https://example.invalid/repo.git"));

        using var check = new Repository(repoPath);
        Assert.Contains(check.Network.Remotes, x => x.Name == "origin" && x.Url == "https://example.invalid/repo.git");
    }

    [Fact]
    public async Task EnsureRemote_RepointsWhenUrlChanged()
    {
        var (bare, _, work) = CreateFixture();
        var bare2 = Path.Combine(_root, "bare2.git");
        Repository.Init(bare2, isBare: true);
        File.WriteAllText(Path.Combine(bare2, "HEAD"), "ref: refs/heads/main\n");

        await _service.EnsureRemoteAsync(Project(work, bare2));

        using var r = new Repository(work);
        Assert.Equal(bare2, r.Network.Remotes["origin"].Url);
    }

    // ---------- SyncDefaultBranchAsync ----------

    [Fact]
    public async Task Sync_FastForwardsWhenBehind()
    {
        var (bare, seed, work) = CreateFixture();
        AdvanceRemote(seed);

        var outcome = await _service.SyncDefaultBranchAsync(Project(work, bare));

        Assert.Equal(RemoteSyncOutcome.FastForwarded, outcome);
        using var r = new Repository(work);
        Assert.Equal("remote change", r.Branches["main"].Tip.MessageShort);
    }

    [Fact]
    public async Task Sync_UpToDateWhenEqual()
    {
        var (bare, _, work) = CreateFixture();

        var outcome = await _service.SyncDefaultBranchAsync(Project(work, bare));

        Assert.Equal(RemoteSyncOutcome.UpToDate, outcome);
    }

    [Fact]
    public async Task Sync_LocalAheadWhenUnpushed()
    {
        var (bare, _, work) = CreateFixture();
        using (var r = new Repository(work))
        {
            File.WriteAllText(Path.Combine(work, "local.txt"), "y");
            Commands.Stage(r, "local.txt");
            r.Commit("local only", Sig(), Sig());
        }

        var outcome = await _service.SyncDefaultBranchAsync(Project(work, bare));

        Assert.Equal(RemoteSyncOutcome.LocalAhead, outcome);
    }

    [Fact]
    public async Task Sync_DivergedWhenBothSidesHaveUniqueCommits()
    {
        var (bare, seed, work) = CreateFixture();
        AdvanceRemote(seed);
        using (var r = new Repository(work))
        {
            File.WriteAllText(Path.Combine(work, "local.txt"), "y");
            Commands.Stage(r, "local.txt");
            r.Commit("local only", Sig(), Sig());
        }

        var outcome = await _service.SyncDefaultBranchAsync(Project(work, bare));

        Assert.Equal(RemoteSyncOutcome.Diverged, outcome);
    }

    // ---------- PushAsync ----------

    [Fact]
    public async Task Push_LandsCommitsOnRemote()
    {
        var (bare, _, work) = CreateFixture();
        using (var r = new Repository(work))
        {
            File.WriteAllText(Path.Combine(work, "pushed.txt"), "z");
            Commands.Stage(r, "pushed.txt");
            r.Commit("to be pushed", Sig(), Sig());
        }

        await _service.PushAsync("main", Project(work, bare, autoPush: true));

        using var b = new Repository(bare);
        Assert.Equal("to be pushed", b.Lookup<Commit>("refs/heads/main")!.MessageShort);
    }

    [Fact]
    public async Task Push_RejectedWhenRemoteMoved()
    {
        var (bare, seed, work) = CreateFixture();
        AdvanceRemote(seed);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.PushAsync("main", Project(work, bare, autoPush: true)));

        Assert.Contains("rejected", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    // ---------- BuildCredentialsProvider ----------

    [Fact]
    public void BuildCredentials_NullSettings_ReturnsNull()
    {
        Assert.Null(RepositoryService.BuildCredentialsProvider(null));
    }

    [Fact]
    public void BuildCredentials_Ssh_ReturnsNull()
    {
        var handler = RepositoryService.BuildCredentialsProvider(new RepositorySettingsModel
        {
            UseSsh = true,
            SshKeyPath = "/home/u/.ssh/id_ed25519",
        });
        Assert.Null(handler);
    }

    [Fact]
    public void BuildCredentials_Anonymous_ReturnsNull()
    {
        Assert.Null(RepositoryService.BuildCredentialsProvider(new RepositorySettingsModel()));
    }

    [Fact]
    public void BuildCredentials_Token_WinsOverPassword()
    {
        var handler = RepositoryService.BuildCredentialsProvider(new RepositorySettingsModel
        {
            Username = "alice",
            AccessToken = "tok-123",
            Password = "pw-456",
        })!;

        var creds = handler("https://example.invalid/repo.git", null, SupportedCredentialTypes.UsernamePassword)
            as UsernamePasswordCredentials;
        Assert.NotNull(creds);
        Assert.Equal("alice", creds!.Username);
        Assert.Equal("tok-123", creds.Password);
    }

    [Fact]
    public void BuildCredentials_Password_UsedWhenNoToken()
    {
        var handler = RepositoryService.BuildCredentialsProvider(new RepositorySettingsModel
        {
            Username = "bob",
            Password = "pw-456",
        })!;

        var creds = handler("https://example.invalid/repo.git", null, SupportedCredentialTypes.UsernamePassword)
            as UsernamePasswordCredentials;
        Assert.NotNull(creds);
        Assert.Equal("bob", creds!.Username);
        Assert.Equal("pw-456", creds.Password);
    }
}
