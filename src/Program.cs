using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using RepoWeaver.Data;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;
using RepoWeaver.Services;
using RepoWeaver.Services.Ai;
using RepoWeaver.ViewModels;
using RepoWeaver.Views;

namespace RepoWeaver;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        var services = new ServiceCollection();

        ConfigureServices(services);
        var provider = services.BuildServiceProvider();

        using (var scope = provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RepoWeaverDbContext>();
            db.Database.EnsureCreated();
            // Legacy databases created before the per-project variable index still carry a global UNIQUE(Name) index that breaks second-project creation — drop it; the model's composite index covers new schemas.
            db.Database.ExecuteSqlRaw("DROP INDEX IF EXISTS \"IX_PromptVariableDefinitions_Name\"");
        }

        BuildAvaloniaApp()
            .AfterSetup(_ =>
            {
                var lifetime = (IClassicDesktopStyleApplicationLifetime)
                    Avalonia.Application.Current!.ApplicationLifetime!;

                var mainWindow = new MainWindow
                {
                    DataContext = provider.GetRequiredService<MainWindowViewModel>(),
                };

                lifetime.MainWindow = mainWindow;

                // Enrolled but locked: prompt for the master password right after the window opens.
                // "Continue locked" keeps the app usable with secrets hidden.
                var protector = provider.GetRequiredService<ILockableSecretProtector>();
                if (protector.IsLocked)
                {
                    Dispatcher.UIThread.Post(async () =>
                    {
                        var dialog = new SecurityDialog
                        {
                            DataContext = new SecurityDialogViewModel(protector, SecurityDialogMode.Unlock)
                        };
                        await dialog.ShowDialog(lifetime.MainWindow);
                    });
                }
            })
            .StartWithClassicDesktopLifetime(args);
    }

    private static void ConfigureServices(ServiceCollection services)
    {
        // ================= DATABASE =================
        var dataRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".repoweaver"
        );
        Directory.CreateDirectory(dataRoot);

        // Per-install keyring, soft-bound to this machine: a copied DB without the keys/ folder is undecryptable elsewhere.
        services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataRoot, "keys")))
            .SetApplicationName($"RepoWeaver@{Environment.MachineName}");

        // Master-password layer over the machine-bound DP keys: v3: values use PBKDF2 → AES-256-GCM,
        // v1:/plaintext values keep flowing through the wrapped DataProtection protector.
        services.AddSingleton(sp =>
            new PasswordSecretProtector(
                new SecretFieldProtector(sp.GetRequiredService<IDataProtectionProvider>().CreateProtector("RepoWeaver.Secrets.v1")),
                sp.GetRequiredService<IDbContextFactory<RepoWeaverDbContext>>(),
                dataRoot));
        services.AddSingleton<ISecretFieldProtector>(sp => sp.GetRequiredService<PasswordSecretProtector>());
        services.AddSingleton<ILockableSecretProtector>(sp => sp.GetRequiredService<PasswordSecretProtector>());

        services.AddDbContextFactory<RepoWeaverDbContext>(options =>
        {
            options.UseSqlite($"Data Source={Path.Combine(dataRoot, "repeweaver.db")}");
        });

        services.AddSingleton<IProjectSessionService, ProjectSessionService>();
        services.AddSingleton<IWorkflowSessionTracker, WorkflowSessionTracker>();
        // ErrorService is a static singleton (ErrorService.Instance) — the DI registration was never resolved and is removed.
        services.AddSingleton<IStorageService, StorageService>();
        services.AddSingleton<IPromptVariableService, PromptVariableService>();
        services.AddSingleton<ViewModelFactory>();
        // Transient: each workflow run gets its own process service so concurrent projects cannot cross-contaminate progress events or token counts.
        services.AddTransient<IAgentRuntime, PiProcessService>();
        services.AddSingleton<IAgentControlService, AgentControlService>();   // per-project registry of the live worker turn (steering).
        services.AddSingleton<IDoomLoopRecoveryPromptBuilder, DoomLoopRecoveryPromptBuilder>();   // same-session doom-loop recovery prompt (ticket #12); wired into the detect→abort→recovery flow in ticket #14.

        services.AddTransient<IHistoryService, HistoryService>();
        services.AddTransient<IProjectService, ProjectService>();
        services.AddTransient<IIssueService, IssueService>();
        services.AddTransient<IPromptService, PromptService>();
        services.AddTransient<ISettingsService, SettingsService>();
        services.AddTransient<IKnowledgeBaseService, KnowledgeBaseService>();
        services.AddTransient<IWorkflowService, WorkflowService>();
        services.AddTransient<IRepositoryService, RepositoryService>();
        services.AddTransient<IPromptParserService, PromptParserService>();
        services.AddTransient<IGitWorkflowService, GitWorkflowService>();
        services.AddTransient<IPullRequestService, PullRequestService>();
        services.AddTransient<IWorkflowProgressService, WorkflowProgressService>();
        services.AddTransient<IWorkflowLogger, WorkflowLogger>();
     
        services.AddHttpClient();
        services.AddMemoryCache();
        services.AddSingleton<IOpenAiVisionService, OpenAiVisionService>();
        services.AddSingleton<IOpenAiChatService, OpenAiChatService>();

        // ViewModels
        services.AddTransient<CreateNewProjectViewModel>();
        services.AddTransient<MarkdownEditorViewModel>();
        services.AddTransient<MainWindowViewModel>();
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<PromptsViewModel>();
        services.AddTransient<IssuesViewModel>();
        services.AddTransient<HistoryViewModel>();
        services.AddTransient<IssueConfigurationViewModel>();
        services.AddTransient<ProjectSettingsViewModel>();
        services.AddTransient<DoomLoopDetectorSettingsViewModel>();
        services.AddTransient<SecuritySettingsViewModel>();
        services.AddTransient<WorkflowSetupViewModel>();
        services.AddTransient<KnowledgeBaseViewModel>();
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder
            .Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
