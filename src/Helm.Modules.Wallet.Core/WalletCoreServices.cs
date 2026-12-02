using Helm.Core.Links;
using Helm.Core.Services;
using Helm.Core.Sync;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helm.Modules.Wallet;

public static class WalletIds
{
    /// <summary>Module id on both apps: the settings file (wallet.json) and the enabled-state key.</summary>
    public const string ModuleId = "wallet";

    public const string DisplayName = "Wallet";

    public const string Description = "Theo dõi chi tiêu: giao dịch trong thông báo ngân hàng (Techcombank, ACB) tự được lưu; gắn danh mục cho từng khoản để thấy tiền đi đâu. Sổ nợ ghi ai nợ ai.";
}

public static class WalletCoreServices
{
    /// <summary>
    /// The platform-neutral part of Wallet: its synced collections, the store, the notification reader and the
    /// page view model. The platform module (Windows or Android) calls this from its own <c>AddWalletModule()</c>.
    /// </summary>
    public static IServiceCollection AddWalletCore(this IServiceCollection services)
    {
        // A transaction is one small record: the latest edit wins. Many deletions at once wait for a confirmation.
        services.AddSyncedCollection(new SyncedCollectionOptions<WalletTransaction>
        {
            Name = WalletStore.TransactionsCollection,
            GuardDeletions = true,
        });
        services.AddSyncedCollection(new SyncedCollectionOptions<WalletCategory> { Name = WalletStore.CategoriesCollection });
        services.AddSyncedCollection(new SyncedCollectionOptions<WalletBudget> { Name = WalletStore.BudgetCollection });
        // The debt book: one record per entry, never edited (only settled), so the latest write wins.
        services.AddSyncedCollection(new SyncedCollectionOptions<WalletDebt> { Name = DebtBook.Collection, GuardDeletions = true });
        // Funds: one small record each (amount, categories, the month's moves); the latest edit wins.
        services.AddSyncedCollection(new SyncedCollectionOptions<WalletFund> { Name = FundBook.Collection, GuardDeletions = true });
        // Recurring bills: one small record each (amount, due day, the months paid); the latest edit wins.
        services.AddSyncedCollection(new SyncedCollectionOptions<WalletBill> { Name = BillBook.Collection, GuardDeletions = true });
        // Savings goals: one record each (price, the money set aside); its photo is a blob, synced first.
        services.AddSyncedCollection(new SyncedCollectionOptions<WalletGoal> { Name = GoalBook.Collection, GuardDeletions = true, BlobReferences = GoalBook.PhotosOf });
        services.AddSyncGroup("wallet.", WalletIds.DisplayName);
        services.AddSingleton(sp => new WalletStore(
            sp.GetRequiredService<ISyncedCollection<WalletTransaction>>(),
            sp.GetRequiredService<ISyncedCollection<WalletCategory>>(),
            sp.GetRequiredService<ISyncedCollection<WalletBudget>>()));
        services.AddSingleton(sp => new DebtBook(sp.GetRequiredService<ISyncedCollection<WalletDebt>>(), sp.GetRequiredService<WalletStore>()));
        services.AddSingleton(sp => new FundBook(sp.GetRequiredService<ISyncedCollection<WalletFund>>(), sp.GetRequiredService<WalletStore>()));
        services.AddSingleton(sp => new GoalBook(sp.GetRequiredService<ISyncedCollection<WalletGoal>>(), sp.GetRequiredService<WalletStore>(), sp.GetService<BlobStore>(),
            sp.GetRequiredService<CheckBook>()));
        // A stock-take is one record; the oldest go by themselves (CheckBook.Keep).
        services.AddSyncedCollection(new SyncedCollectionOptions<WalletCheck> { Name = CheckBook.Collection });
        services.AddSingleton(sp => new CheckBook(sp.GetRequiredService<ISyncedCollection<WalletCheck>>(), sp.GetRequiredService<WalletStore>(),
            sp.GetRequiredService<CreditBook>()));
        // Split sessions (money paid for friends until they pay back) and credits (cards, loans): one record each.
        services.AddSyncedCollection(new SyncedCollectionOptions<WalletSplit> { Name = SplitBook.Collection, GuardDeletions = true });
        services.AddSingleton(sp => new SplitBook(sp.GetRequiredService<ISyncedCollection<WalletSplit>>(), sp.GetRequiredService<WalletStore>()));
        services.AddSyncedCollection(new SyncedCollectionOptions<WalletCredit> { Name = CreditBook.Collection, GuardDeletions = true });
        services.AddSingleton(sp => new CreditBook(sp.GetRequiredService<ISyncedCollection<WalletCredit>>(), sp.GetRequiredService<WalletStore>()));
        // An account's picture: one small record each, its picture a blob, synced first.
        services.AddSyncedCollection(new SyncedCollectionOptions<WalletAccountLook> { Name = AccountBook.Collection, BlobReferences = AccountBook.PhotosOf });
        services.AddSingleton(sp => new AccountBook(sp.GetRequiredService<ISyncedCollection<WalletAccountLook>>(), sp.GetService<BlobStore>()));
        services.AddSingleton(sp => new BillBook(sp.GetRequiredService<ISyncedCollection<WalletBill>>(), sp.GetRequiredService<WalletStore>()));
        services.AddSingleton<WalletCapture>();
        // Quick Capture: "/s 50k coffee" and "/d Nam 200k".
        services.AddSingleton<Helm.Core.Capture.ICaptureTarget, SpendCaptureTarget>();
        services.AddSingleton<Helm.Core.Capture.ICaptureTarget, DebtCaptureTarget>();
        // The AI agents' tools for the debt book (Helm's MCP server, Windows).
        services.AddSingleton<Helm.Core.Mcp.IMcpToolProvider, WalletMcpTools>();
        // The agent tools for a bill split among friends, a debt reminder to share, recurring bills.
        services.AddSingleton<Helm.Core.Mcp.IMcpToolProvider, WalletShareTools>();
        services.AddSingleton<Helm.Core.Mcp.IMcpToolProvider, BillMcpTools>();
        services.AddSingleton<Helm.Core.Mcp.IMcpToolProvider, GoalMcpTools>();
        services.AddSingleton<Helm.Core.Mcp.IMcpToolProvider, SplitCreditMcpTools>();
        // The overview's layout: one record for every device, the latest change wins.
        services.AddSyncedCollection(new SyncedCollectionOptions<OverviewLayout> { Name = OverviewLayoutBook.Collection });
        services.AddSingleton(sp => new OverviewLayoutBook(sp.GetRequiredService<ISyncedCollection<OverviewLayout>>()));
        services.AddSingleton<Helm.Core.Mcp.IMcpToolProvider>(sp => new OverviewMcpTools(sp, sp.GetRequiredService<IUiDispatcher>()));
        services.TryAddSingleton(sp => new DebtsViewModel(
            sp.GetRequiredService<DebtBook>(),
            sp.GetRequiredService<IUiDispatcher>(),
            sp.GetRequiredService<Helm.Shell.Services.IDialogService>(),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<DebtsViewModel>>(),
            sp.GetService<LinkHub>()));
        // Windows registers it again through AddHelmModule; one instance either way.
        services.TryAddSingleton<WalletViewModel>();
        return services;
    }

    /// <summary>
    /// People in the debt book as link targets (notes link to them). The platform passes its Wallet content page, which
    /// opens a linked person.
    /// </summary>
    public static IServiceCollection AddWalletLinks(this IServiceCollection services, Type contentPage) =>
        services.AddWalletLinks(navigation => navigation.ShowPage(contentPage));

    /// <summary>As above, with how the platform opens Wallet (Windows: <c>ShowTool(WalletIds.ModuleId)</c>).</summary>
    public static IServiceCollection AddWalletLinks(this IServiceCollection services, Action<IShellNavigation> showWallet) =>
        services.AddHelmLinks().AddSingleton<ILinkProvider>(sp => new DebtLinkProvider(sp.GetRequiredService<DebtBook>(), key =>
        {
            showWallet(sp.GetRequiredService<IShellNavigation>());
            sp.GetRequiredService<WalletViewModel>().ShowPerson(key);
        }));
}
