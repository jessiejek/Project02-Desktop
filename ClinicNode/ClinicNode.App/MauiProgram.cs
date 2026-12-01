// JJQR - AI (Nov 21, 2026) - MAUI host: local SQLite, native shell, no embedded browser.
// AddClinicNodeAppServices is the real service graph; CreateMauiApp is the platform wrapper. Tests build the same graph with file/memory stores.
using ClinicNode.App.Services;
using ClinicNode.App.Services.Files;
using ClinicNode.App.Services.Backup;
using ClinicNode.App.ViewModels.Admin;
using ClinicNode.App.ViewModels.Doctor.Extra;
using ClinicNode.App.ViewModels.Staff;
using ClinicNode.App.Views;
using ClinicNode.App.Views.Admin;
using ClinicNode.App.Views.Doctor;
using ClinicNode.App.Views.Doctor.Extra;
using ClinicNode.App.Views.Shared;
using ClinicNode.App.Views.Settings.Node;
using ClinicNode.App.Views.Staff;
using ClinicNode.Core;
using ClinicNode.Core.Admin;
using ClinicNode.Core.Auth;
using ClinicNode.Core.DoctorExtra;
using ClinicNode.Core.NodeSettings;
using ClinicNode.Core.Staff;
using ClinicNode.Data;
using ClinicNode.Sync;
using ClinicNode.Sync.Auth;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

using ClinicNode.Core.Diagnostics;
namespace ClinicNode.App;

/// <summary>Switches used by the test host so the same graph can run without SecureStorage / a real printer.</summary>
public sealed class ClinicNodeAppHostOptions
{
    /// <summary>When true (the app), use SecureStorage + Preferences + MauiPrinter. Tests set this to false.</summary>
    public bool UsePlatformStores { get; init; } = true;
    public IEmailMemory? EmailMemory { get; init; }
}

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("Inter-Regular.ttf", "Inter");
                fonts.AddFont("Inter-Medium.ttf", "InterMedium");
                fonts.AddFont("Inter-SemiBold.ttf", "InterSemiBold");
                fonts.AddFont("fa-solid-900.ttf", "FASolid");
                fonts.AddFont("fa-regular-400.ttf", "FARegular");
            });
#if WINDOWS
        //JJQR - AI (2026-12-01) - why: MAUI's Windows ticker piles up frame callbacks and freezes the app (see WindowsTicker); Replace works whether MAUI registered its own before or not
        builder.Services.Replace(ServiceDescriptor.Scoped<Microsoft.Maui.Animations.ITicker>(_ => new ClinicNode.App.WinUI.WindowsTicker()));
        //JJQR - END
#endif

        try { SQLitePCL.Batteries_V2.Init(); }
        catch { /* bundled by EF / SQLitePCLRaw if already initialized */ }

#if CLINIC_PROD
        ClinicNode.Core.Diagnostics.DevNetworkLog.Enabled = false; //JJQR - AI (Nov 22, 2026) - the packaged app has no developer log //JJQR - END
#endif
        var dataDir = Path.Combine(FileSystem.AppDataDirectory, "ClinicNode");
        ClinicNode.Core.Diagnostics.ClinicErrorLog.Directory = dataDir; //JJQR - AI (Nov 23, 2026) - errors.log next to the database //JJQR - END
#if MACCATALYST
        ClinicNode.App.Platforms.MacCatalyst.LegacySandboxMigration.Run(dataDir); //JJQR - AI (Nov 23, 2026) - copy the old sandbox data once //JJQR - END
#endif
        var options = new NodeOptions
        {
            DataDirectory = dataDir,
            Demo = IsDemo(dataDir),
            CloudBaseUrl = Environment.GetEnvironmentVariable("CLINIC_NODE_CLOUD_URL") ?? DefaultCloudUrl(),
        };
        AddClinicNodeAppServices(builder.Services, options, new ClinicNodeAppHostOptions
        {
            UsePlatformStores = true,
            EmailMemory = new PreferencesEmailMemory(),
        });

#if DEBUG
        builder.Logging.AddDebug();
#endif
        //JJQR - AI (Nov 21, 2026) - Mac multi-line text areas have no border by default: draw one so every text area is clearly a box
#if MACCATALYST || IOS
        Microsoft.Maui.Handlers.EditorHandler.Mapper.AppendToMapping("ClinicEditorBorder", (handler, view) =>
        {
            var tv = handler.PlatformView;
            tv.Layer.BorderWidth = 1;
            tv.Layer.BorderColor = UIKit.UIColor.FromRGB(0xC3, 0xCB, 0xD3).CGColor;
            tv.Layer.CornerRadius = 8;
            tv.Layer.MasksToBounds = true;
            tv.BackgroundColor = UIKit.UIColor.White;
            tv.TextContainerInset = new UIKit.UIEdgeInsets(10, 8, 10, 8);
            tv.FocusEffect = null; // no heavy blue system focus ring
        });
#if MACCATALYST
        ClinicNode.App.Platforms.MacCatalyst.NativeUiEnhancements.Register(); //JJQR - AI (Nov 22, 2026) - pointer cursor + click debounce for the whole app //JJQR - END
#endif
        Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("ClinicEntryFocus", (handler, view) => handler.PlatformView.FocusEffect = null);
#endif
        //JJQR - END
#if WINDOWS
        ClinicNode.App.WinUI.NativeUiEnhancements.Register(builder); //JJQR - AI (Nov 23, 2026) - WINDOWS ONLY: UI scale, double-click guard + hand cursor, Esc / Enter (all in Platforms/Windows) //JJQR - END
#endif
        return builder.Build();
    }

    /// <summary>
    /// The real Clinic Node service graph (Core, staff, admin, doctor-extra, sync, printing, every Page and ViewModel).
    /// Tests call this on a plain ServiceCollection with <see cref="ClinicNodeAppHostOptions.UsePlatformStores"/> set to false.
    /// </summary>
    public static IServiceCollection AddClinicNodeAppServices(IServiceCollection services, NodeOptions options, ClinicNodeAppHostOptions? host = null)
    {
        host ??= new ClinicNodeAppHostOptions();
        var dataDir = options.DataDirectory;

        services.AddClinicNodeCore(options, host.EmailMemory ?? (host.UsePlatformStores ? new PreferencesEmailMemory() : new FileEmailMemory(dataDir)));
        services.AddClinicNodeStaff();
        services.AddSingleton<IStaffProfileService>(sp =>
            new SessionRefreshingStaffProfileService(
                ActivatorUtilities.CreateInstance<StaffProfileService>(sp),
                sp.GetRequiredService<IAuthService>()));
        services.AddClinicNodeAdmin();
        services.AddClinicNodeDoctorExtra();

        if (host.UsePlatformStores)
            services.AddSingleton<INodeCredentialStore, SecureStorageNodeCredentialStore>();
        else
            services.TryAddSingleton<INodeCredentialStore, InMemoryNodeCredentialStore>();
        services.AddClinicNodeSync(host.UsePlatformStores ? o => o.HttpHandlerFactory = () => new DevLogHandler("sync", new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) : null); //JJQR - AI (Nov 22, 2026) - developer log //JJQR - END
        // JJQR - AI (Nov 21, 2026) - online-first: API client + connectivity monitor + Api-or-Local routers (docs/ONLINE-FIRST.md). The URL is the same one sync uses.
        ClinicNode.Api.OnlineFirst.ApiServiceCollectionExtensions.AddClinicNodeOnlineFirst(services, sp => sp.GetRequiredService<ISyncEndpoint>().BaseUrl, host.UsePlatformStores ? o => o.HttpHandlerFactory = () => new DevLogHandler("api", new SharedHandlerLease(SharedApiHandler(o.RequestTimeout))) : null); //JJQR - AI (Nov 22, 2026) - developer log //JJQR - END
        // JJQR - END
        //JJQR - AI (21 Nov 2026) - wave-end wiring (allen0): online-first modules. Order matters: after AddClinicNodeOnlineFirst; nothing calls AddClinicNodeAdmin() after AddAdminModule.
        ClinicNode.App.Shared.SharedModule.AddClinicNodeShared(services, host.UsePlatformStores);
        ClinicNode.App.StaffModule.AddStaffModule(services);
        ClinicNode.App.Admin.AdminModule.AddAdminModule(services);
        ClinicNode.App.Doctor.DoctorModule.AddDoctorModule(services);
        ClinicNode.App.DoctorExtraModule.AddDoctorExtraModule(services);
        ClinicNode.App.DoctorExtra2Module.AddDoctorExtra2Module(services);
        //JJQR - END

        // JJQR - AI (Nov 21, 2026) - This-computer settings: encryption status, backup coordinator, page.
        // Plaintext is the default result so tests and the current host can resolve the graph without
        // running EncryptedDatabaseStartup (which would rewrite the live clinic-node.db).
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(DatabaseEncryptionResult.Plaintext);
        if (host.UsePlatformStores)
            services.AddSingleton<IBackupFileExchange, BackupFileExchange>();
        else
            services.AddSingleton<IBackupFileExchange, NullBackupFileExchange>();
        services.AddSingleton(sp => new NodeBackupCoordinator(
            sp.GetRequiredService<NodeOptions>(),
            sp.GetRequiredService<DatabaseEncryptionResult>(),
            sp.GetRequiredService<IBackupFileExchange>(),
            cacheDir: host.UsePlatformStores ? null : dataDir,
            appVersion: host.UsePlatformStores ? null : "test",
            machine: host.UsePlatformStores ? null : "test"));
        services.AddTransient<NodeSettingsPage>();
        // JJQR - END

        services.AddSingleton<ClinicNode.App.Services.AppUpdateService>(); //JJQR - AI (Nov 22, 2026) - OTA //JJQR - END
        services.AddSingleton(ClinicNode.Core.Printing.PrintingOptions.Load(dataDir));
        services.AddSingleton<ClinicNode.Core.Printing.IPtrPrintChoice>(new ClinicNode.Core.Printing.PtrPrintChoice(dataDir)); //JJQR - AI (Nov 24, 2026) - "Include PTR in print", off by default //JJQR - END
        services.AddSingleton<ClinicNode.Core.Print.IPrintDocumentFactory, ClinicNode.Core.Printing.ClinicFormsPrintDocumentFactory>();
        if (host.UsePlatformStores)
        {
            //JJQR - AI (Nov 24, 2026) - clinic-wide print settings (mode + backgrounds): this computer's copy lives in {dataDir}/print-policy, so printing works offline
            services.AddSingleton<ClinicNode.Api.Services.ApiClinicPrintPolicy>(sp =>
                new ClinicNode.Api.Services.ApiClinicPrintPolicy(sp.GetRequiredService<ClinicNode.Api.Http.IApiClient>(), dataDir));
            services.AddSingleton<ClinicNode.Core.Printing.IClinicPrintPolicy>(sp => sp.GetRequiredService<ClinicNode.Api.Services.ApiClinicPrintPolicy>());
            services.AddSingleton<ClinicNode.Core.Printing.IPrintConfigAdmin>(sp => sp.GetRequiredService<ClinicNode.Api.Services.ApiClinicPrintPolicy>());
            //JJQR - END
            services.AddSingleton<MauiPrinter>();
            services.AddSingleton<IPrinter>(sp => sp.GetRequiredService<MauiPrinter>());
            services.AddSingleton<ClinicNode.Core.Printing.IReceiptPrinter>(sp => sp.GetRequiredService<MauiPrinter>());
        }
        // else the test host registers fakes after this call

        // ---- pages & view-models (staff, admin, doctor) ----
        services.AddTransient<LoginPage>();
        services.AddTransient<TodayPage>();
        services.AddTransient<NewWalkInPage>();
        services.AddTransient<ConsultationPage>();
        services.AddTransient<WalkInWizardViewModel>();
        services.AddTransient<DoctorAppointmentsViewModel>();

        services.AddTransient<StaffWalkInPage>();
        services.AddTransient<StaffPatientsPage>();
        services.AddTransient<StaffDoctorStatusPage>();
        services.AddTransient<StaffAnnouncementsPage>();
        services.AddTransient<StaffProfilePage>();
        services.AddTransient<StaffHomePage>();
        services.AddTransient<StaffQueuePage>();
        services.AddTransient<StaffPaymentsPage>();

        services.AddTransient<AdminDashboardViewModel>();
        services.AddTransient<AdminBookingsViewModel>();
        services.AddTransient<AdminBookingDetailViewModel>();
        services.AddTransient<AdminPatientsViewModel>();
        services.AddTransient<AdminPatientDetailViewModel>();
        services.AddTransient<AdminDoctorsViewModel>();
        services.AddTransient<AdminDoctorNewViewModel>();
        services.AddTransient<AdminDoctorEditViewModel>();
        services.AddTransient<AdminStaffViewModel>();
        services.AddTransient<AdminAnnouncementsViewModel>();
        services.AddTransient<AdminSettingsViewModel>();
        services.AddTransient<AdminAuditViewModel>();
        services.AddTransient<AdminReportsViewModel>();
        services.AddTransient<AdminHomePage>();
        services.AddTransient<AdminWalkInPage>();
        services.AddTransient<AdminBookingsPage>();
        services.AddTransient<AdminBookingDetailPage>();
        services.AddTransient<AdminPatientsPage>();
        services.AddTransient<AdminPatientDetailPage>();
        services.AddTransient<AdminDoctorsPage>();
        services.AddTransient<AdminDoctorNewPage>();
        services.AddTransient<AdminDoctorEditPage>();
        services.AddTransient<AdminStaffPage>();
        services.AddTransient<AdminAnnouncementsPage>();
        services.AddTransient<AdminSettingsPage>();
        services.AddTransient<AdminAuditPage>();
        services.AddTransient<AdminReportsPage>();
        services.AddTransient<AdminRegisterNodePage>();
        services.AddTransient<SyncConflictsPage>();
        // JJQR - AI (Nov 21, 2026) - IFileSaver, TopBar, allen3 doctor extra pages
        services.AddSingleton<IFileSaver, FileSaver>();
        services.AddTransient<TopBarView>();
        services.AddTransient<DoctorAppointmentsPage>();
        services.AddTransient<DoctorPatientsPage>();
        services.AddTransient<DoctorSchedulePage>();
        services.AddTransient<DoctorProfilePage>();
        services.AddTransient<DoctorTemplatesPage>();
        // JJQR - END
        services.AddSingleton<AppShell>();
        return services;
    }

    //JJQR - AI (Nov 22, 2026) - ONE connection pool for the three API clients (health, calls, sign-in): one TLS setup, HTTP/2 multiplexing, kept warm. Before, each client opened and paid for its own connection.
    static SocketsHttpHandler? _sharedApi;
    static SocketsHttpHandler SharedApiHandler(TimeSpan connectTimeout) => _sharedApi ??= new SocketsHttpHandler
    {
        ConnectTimeout = connectTimeout,
        PooledConnectionLifetime = TimeSpan.FromMinutes(10),
        PooledConnectionIdleTimeout = TimeSpan.FromMinutes(5),
        EnableMultipleHttp2Connections = true,
        KeepAlivePingPolicy = HttpKeepAlivePingPolicy.WithActiveRequests,
        KeepAlivePingDelay = TimeSpan.FromSeconds(30),
    };
    //JJQR - END

    //JJQR - AI (Nov 22, 2026) - installer: an INSTALLED copy has no environment variable, so a release build starts with the live clinic server address (an admin can still change it in Settings > This computer). Debug builds keep using the variable / saved address.
    const string ProductionCloudUrl = "https://chococheese0660-001-site1.gtempurl.com";
    static string DefaultCloudUrl()
    {
#if DEBUG && !CLINIC_PROD
        return "";
#else
        return ProductionCloudUrl;
#endif
    }
    //JJQR - END

    static bool IsDemo(string dataDir)
    {
        var env = Environment.GetEnvironmentVariable("CLINIC_NODE_DEMO");
        if (string.Equals(env, "0", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(env, "false", StringComparison.OrdinalIgnoreCase))
            return false;
        if (string.Equals(env, "1", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(env, "true", StringComparison.OrdinalIgnoreCase))
            return true;
#if DEBUG && !CLINIC_PROD
        //JJQR - AI (Nov 23, 2026) - owner's dev copy showed "Could not open the local clinic database": a debug build starts in demo mode and tried to seed sample accounts and patients into the owner's REAL database. A computer that is registered with the clinic server (it has a node credential)
        // holds real data: never seed demo data into it, even in a debug build. An empty test folder still gets the demo data.
        return !File.Exists(Path.Combine(dataDir, "cloud-node-credential.json"));
        //JJQR - END
#else
        return false;
#endif
    }
}
// JJQR - END
