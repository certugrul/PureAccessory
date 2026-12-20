using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using ERP.Desktop.Services;
using ERP.Desktop.Views;

namespace ERP.Desktop;

public partial class MainWindow : Window
{
    private readonly Dictionary<Type, Page> _pageCache = new();
    private bool _isSidebarCollapsed = false;

    public MainWindow()
    {
        InitializeComponent();
        EnsureLogoLoaded();
        UpdateStoreBranding();
        ThemeService.ThemeChanged += _ => UpdateStoreBranding();
        Closing += MainWindow_Closing;
        ApplyUserPermissions();

        // Frame navigasyon geçmişini temizle: Sayfalar arası geçişte eski görsel ağaçların RAM'de birikmesini önle
        MainFrame.Navigated += (s, e) =>
        {
            try
            {
                while (MainFrame.NavigationService.RemoveBackEntry() != null) { }
            }
            catch { }
        };

        if (AuthService.CurrentUser?.CanAccessDashboard == true)
        {
            NavigateToPage<DashboardView>();
        }
        else if (AuthService.CurrentUser?.CanAccessSales == true)
        {
            NavigateToPage<SalesView>();
        }
        else if (AuthService.CurrentUser?.CanAccessProducts == true)
        {
            NavigateToPage<ProductsView>();
        }
        else
        {
            NavigateToPage<ReportsView>();
        }
    }

    private void EnsureLogoLoaded()
    {
        try
        {
            var uri = new Uri("pack://application:,,,/ERP.Desktop;component/Assets/AppLogo.png", UriKind.Absolute);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bmp.UriSource = uri;
            bmp.EndInit();
            ImgLogo.Source = bmp;
            return;
        }
        catch { }

        try
        {
            var localPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "AppLogo.png");
            if (File.Exists(localPath))
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bmp.UriSource = new Uri(localPath, UriKind.Absolute);
                bmp.EndInit();
                ImgLogo.Source = bmp;
            }
        }
        catch { }
    }

    private void MainFrame_Navigating(object? sender, NavigatingCancelEventArgs e)
    {
        if (MainFrame.Content is SalesView salesView && salesView.HasActiveCart)
        {
            if (e.Content is SalesView)
            {
                e.Cancel = true;
                return;
            }

            var result = MessageBox.Show(
                "Satış ekranında açık bir fiş ve eklenmiş ürünler bulunmaktadır!\n\n" +
                "Satış menüsünden çıkabilmek için önce fişi iptal etmelisiniz.\n\n" +
                "Açık fişi şimdi iptal edip menüden çıkmak istiyor musunuz?",
                "Fiş İptali Gerekli",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result == MessageBoxResult.Yes)
            {
                salesView.CancelReceipt(promptUser: false);
            }
            else
            {
                e.Cancel = true;
            }
        }
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (MainFrame.Content is SalesView salesView && salesView.HasActiveCart)
        {
            var result = MessageBox.Show(
                "Satış ekranında açık bir fiş ve eklenmiş ürünler bulunmaktadır!\n\n" +
                "Programdan çıkabilmek için önce fişi iptal etmelisiniz.\n\n" +
                "Açık fişi şimdi iptal edip kapatmak istiyor musunuz?",
                "Fiş İptali Gerekli",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result == MessageBoxResult.Yes)
            {
                salesView.CancelReceipt(promptUser: false);
            }
            else
            {
                e.Cancel = true;
            }
        }
    }

    private void NavigateToPage<T>() where T : Page, new()
    {
        if (!_pageCache.TryGetValue(typeof(T), out var page))
        {
            page = new T();
            _pageCache[typeof(T)] = page;
        }

        NavigateSafely(page);
    }

    private void NavigateSafely(Page targetPage)
    {
        var user = AuthService.CurrentUser;
        if (user != null && !user.IsAdmin)
        {
            bool hasAccess = targetPage switch
            {
                SalesView => user.CanAccessSales,
                ProductsView => user.CanAccessProducts,
                WarehouseView => user.CanAccessWarehouse,
                CariView => user.CanAccessCari,
                CashView => user.CanAccessCash,
                BankView => user.CanAccessBank,
                InvoicesView => user.CanAccessInvoices,
                ReportsView => user.CanAccessReports,
                DashboardView => user.CanAccessDashboard,
                UsersView => user.CanAccessUsers,
                _ => true
            };

            if (!hasAccess)
            {
                MessageBox.Show(
                    "Bu bölüme erişim yetkiniz kısıtlanmıştır!\n\nLütfen sistem yöneticiniz ile iletişime geçiniz.",
                    "Yetkisiz Erişim",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }
        }

        if (MainFrame.Content is SalesView salesView && salesView.HasActiveCart)
        {
            if (targetPage is SalesView)
            {
                return;
            }

            var result = MessageBox.Show(
                "Satış ekranında açık bir fiş ve eklenmiş ürünler bulunmaktadır!\n\n" +
                "Satış menüsünden çıkabilmek için önce fişi iptal etmelisiniz.\n\n" +
                "Açık fişi şimdi iptal edip çıkmak istiyor musunuz?",
                "Fiş İptali Gerekli",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result == MessageBoxResult.Yes)
            {
                salesView.CancelReceipt(promptUser: false);
                MainFrame.Navigate(targetPage);
                UpdateActiveNavButton(targetPage);
                AnimatePageTransition();
            }
            return;
        }

        if (MainFrame.Content == targetPage)
        {
            return;
        }

        try
        {
            MainFrame.Navigate(targetPage);
            UpdateActiveNavButton(targetPage);
            AnimatePageTransition();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Sayfa açılırken bir hata oluştu:\n{ex.Message}", "Sayfa Yükleme Hatası", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void AnimatePageTransition()
    {
        try
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

            var fadeAnim = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = ease
            };
            MainFrame.BeginAnimation(OpacityProperty, fadeAnim);

            if (FrameSlideTransform != null)
            {
                var slideAnim = new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(180))
                {
                    EasingFunction = ease
                };
                FrameSlideTransform.BeginAnimation(TranslateTransform.YProperty, slideAnim);
            }
        }
        catch { }
    }

    private void UpdateActiveNavButton(Page activePage)
    {
        var map = new (Button Btn, bool IsActive)[]
        {
            (BtnNavDashboard, activePage is DashboardView),
            (BtnNavSales, activePage is SalesView),
            (BtnNavProducts, activePage is ProductsView),
            (BtnNavWarehouse, activePage is WarehouseView),
            (BtnNavCari, activePage is CariView),
            (BtnNavCash, activePage is CashView),
            (BtnNavBank, activePage is BankView),
            (BtnNavDebts, activePage is DebtsView),
            (BtnNavInvoices, activePage is InvoicesView),
            (BtnNavReports, activePage is ReportsView),
            (BtnNavUsers, activePage is UsersView)
        };

        foreach (var (btn, isActive) in map)
        {
            if (btn != null)
            {
                btn.Tag = isActive ? "Active" : null;
            }
        }

        if (activePage is not ReportsView && ReportsSubMenuPanel != null)
        {
            ReportsSubMenuPanel.Visibility = Visibility.Collapsed;
            if (ChevronNavReports != null) ChevronNavReports.Text = "▸";
        }
    }

    private string _activeReportSection = "Z";

    public void SyncActiveReportSubmenu(string sectionKey)
    {
        _activeReportSection = sectionKey;
        if (ReportsSubMenuPanel != null && !_isSidebarCollapsed)
        {
            ReportsSubMenuPanel.Visibility = Visibility.Visible;
            if (ChevronNavReports != null) ChevronNavReports.Text = "▾";
        }

        bool isDaily = sectionKey is "Z" or "X";
        bool isGeneral = sectionKey is "SALES" or "MONTHLY_SALES" or "YEARLY_SALES" or "MONTHLY_PRODUCTS" or "PROFIT_LOSS";

        if (isDaily)
        {
            if (ReportsDailySubPanel != null) ReportsDailySubPanel.Visibility = Visibility.Visible;
            if (ChevronReportsDaily != null) ChevronReportsDaily.Text = "▾";
            if (ReportsGeneralSubPanel != null) ReportsGeneralSubPanel.Visibility = Visibility.Collapsed;
            if (ChevronReportsGeneral != null) ChevronReportsGeneral.Text = "▸";
        }
        else if (isGeneral)
        {
            if (ReportsGeneralSubPanel != null) ReportsGeneralSubPanel.Visibility = Visibility.Visible;
            if (ChevronReportsGeneral != null) ChevronReportsGeneral.Text = "▾";
            if (ReportsDailySubPanel != null) ReportsDailySubPanel.Visibility = Visibility.Collapsed;
            if (ChevronReportsDaily != null) ChevronReportsDaily.Text = "▸";
        }

        // Tag değerini koruyarak aktif alt öğe görünümünü güncelle
        var keys = new (Button? Btn, string Key)[]
        {
            (BtnSubRepZ, "Z"),
            (BtnSubRepX, "X"),
            (BtnSubRepSales, "SALES"),
            (BtnSubRepMonthly, "MONTHLY_SALES"),
            (BtnSubRepYearly, "YEARLY_SALES"),
            (BtnSubRepProducts, "MONTHLY_PRODUCTS"),
            (BtnSubRepPL, "PROFIT_LOSS"),
            (BtnSubRepArchive, "ARCHIVE")
        };
        foreach (var (b, k) in keys)
        {
            if (b == null) continue;
            b.Foreground = k == sectionKey
                ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#C49A45"))
                : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#A8A29E"));
            b.Background = k == sectionKey
                ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#26211D"))
                : Brushes.Transparent;
            b.FontWeight = k == sectionKey ? FontWeights.SemiBold : FontWeights.Medium;
        }
    }

    private void ToggleSidebar_Click(object sender, RoutedEventArgs e)
    {
        _isSidebarCollapsed = !_isSidebarCollapsed;
        ApplySidebarState(animate: true);
    }

    private void ApplySidebarState(bool animate = false)
    {
        var settings = ThemeService.Current;
        double targetWidth = _isSidebarCollapsed ? 66 : (settings.CompactMode ? 196 : 228);

        if (SidebarBorder != null)
        {
            if (animate)
            {
                var widthAnim = new DoubleAnimation(targetWidth, TimeSpan.FromMilliseconds(200))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                SidebarBorder.BeginAnimation(WidthProperty, widthAnim);
            }
            else
            {
                SidebarBorder.BeginAnimation(WidthProperty, null);
                SidebarBorder.Width = targetWidth;
            }
        }

        var textVis = _isSidebarCollapsed ? Visibility.Collapsed : Visibility.Visible;

        if (BrandLogoContainer != null) BrandLogoContainer.Visibility = textVis;
        if (BrandTextPanel != null) BrandTextPanel.Visibility = textVis;
        if (BadgeUserRole != null) BadgeUserRole.Visibility = textVis;
        if (UserInfoPanel != null) UserInfoPanel.Visibility = textVis;
        if (VersionBadgeBorder != null) VersionBadgeBorder.Visibility = textVis;
        if (ChevronNavReports != null) ChevronNavReports.Visibility = textVis;
        if (_isSidebarCollapsed && ReportsSubMenuPanel != null)
        {
            ReportsSubMenuPanel.Visibility = Visibility.Collapsed;
            if (ChevronNavReports != null) ChevronNavReports.Text = "▸";
        }

        TextBlock?[] labels =
        {
            LblNavDashboard, LblNavSales, LblNavProducts, LblNavWarehouse,
            LblNavCari, LblNavCash, LblNavBank, LblNavDebts,
            LblNavInvoices, LblNavReports, LblNavUsers, LblNavSettings
        };

        foreach (var lbl in labels)
        {
            if (lbl != null) lbl.Visibility = textVis;
        }

        Button?[] navButtons =
        {
            BtnNavDashboard, BtnNavSales, BtnNavProducts, BtnNavWarehouse,
            BtnNavCari, BtnNavCash, BtnNavBank, BtnNavDebts,
            BtnNavInvoices, BtnNavReports, BtnNavUsers, BtnNavSettings
        };

        foreach (var btn in navButtons)
        {
            if (btn != null)
            {
                btn.HorizontalContentAlignment = _isSidebarCollapsed
                    ? HorizontalAlignment.Center
                    : HorizontalAlignment.Stretch;
                btn.Padding = _isSidebarCollapsed ? new Thickness(0) : new Thickness(10, 0, 10, 0);
            }
        }

        if (IconToggleSidebar != null)
        {
            IconToggleSidebar.Data = Geometry.Parse("M3,6 H21 M3,12 H21 M3,18 H21");
        }

        if (BtnToggleSidebar != null)
        {
            if (_isSidebarCollapsed)
            {
                Grid.SetColumn(BtnToggleSidebar, 0);
                Grid.SetColumnSpan(BtnToggleSidebar, 3);
                BtnToggleSidebar.HorizontalAlignment = HorizontalAlignment.Center;
                BtnToggleSidebar.ToolTip = "Menüyü Genişlet";
            }
            else
            {
                Grid.SetColumn(BtnToggleSidebar, 2);
                Grid.SetColumnSpan(BtnToggleSidebar, 1);
                BtnToggleSidebar.HorizontalAlignment = HorizontalAlignment.Right;
                BtnToggleSidebar.ToolTip = "Menüyü Daralt";
            }
        }
    }

    private void ApplyUserPermissions()
    {
        var user = AuthService.CurrentUser;
        if (user == null) return;

        // Modül İzinlerine Göre Menü Görünürlüğü
        BtnNavSales.Visibility = user.CanAccessSales ? Visibility.Visible : Visibility.Collapsed;
        BtnNavProducts.Visibility = user.CanAccessProducts ? Visibility.Visible : Visibility.Collapsed;
        BtnNavWarehouse.Visibility = user.CanAccessWarehouse ? Visibility.Visible : Visibility.Collapsed;
        BtnNavCari.Visibility = user.CanAccessCari ? Visibility.Visible : Visibility.Collapsed;
        BtnNavCash.Visibility = user.CanAccessCash ? Visibility.Visible : Visibility.Collapsed;
        BtnNavBank.Visibility = user.CanAccessBank ? Visibility.Visible : Visibility.Collapsed;
        BtnNavDebts.Visibility = (user.CanAccessDebts || user.IsAdmin) ? Visibility.Visible : Visibility.Collapsed;
        BtnNavInvoices.Visibility = user.CanAccessInvoices ? Visibility.Visible : Visibility.Collapsed;
        BtnNavReports.Visibility = user.CanAccessReports ? Visibility.Visible : Visibility.Collapsed;
        BtnNavDashboard.Visibility = user.CanAccessDashboard ? Visibility.Visible : Visibility.Collapsed;
        BtnNavUsers.Visibility = user.CanAccessUsers ? Visibility.Visible : Visibility.Collapsed;

        // Kullanıcı Rozeti & Adı (Unslop: emoji yerine baş harf)
        TxtUserName.Text = user.FullName;
        TxtUserRole.Text = user.RoleDisplayName;

        string initial = !string.IsNullOrWhiteSpace(user.FullName)
            ? user.FullName.Trim()[0].ToString().ToUpperInvariant()
            : "K";
        TxtUserIcon.Text = initial;

        if (user.IsAdmin)
        {
            BadgeUserRole.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#B08938"));
            TxtUserIcon.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFFFFF"));
        }
        else
        {
            BadgeUserRole.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3F3831"));
            TxtUserIcon.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FAF8F5"));
        }
    }

    private void SwitchUser_Click(object sender, RoutedEventArgs e)
    {
        if (MainFrame.Content is SalesView salesView && salesView.HasActiveCart)
        {
            var result = MessageBox.Show(
                "Satış ekranında açık bir fiş ve eklenmiş ürünler bulunmaktadır!\n\n" +
                "Kullanıcı değiştirebilmek için önce açık fişi iptal etmelisiniz.\n\n" +
                "Açık fişi şimdi iptal edip kullanıcı değiştirmek istiyor musunuz?",
                "Fiş İptali Gerekli",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result == MessageBoxResult.Yes)
            {
                salesView.CancelReceipt(promptUser: false);
            }
            else
            {
                return;
            }
        }

        // ERP'yi kapatıp login ekranına dön
        AuthService.Logout();
        Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        this.Close();

        var loginWin = new LoginWindow();
        if (loginWin.ShowDialog() == true)
        {
            var newMainWindow = new MainWindow();
            Application.Current.MainWindow = newMainWindow;
            Application.Current.ShutdownMode = ShutdownMode.OnMainWindowClose;
            newMainWindow.Show();
        }
        else
        {
            try
            {
                Application.Current.Shutdown();
            }
            catch
            {
                Environment.Exit(0);
            }
        }
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var win = new SettingsWindow { Owner = this };
            if (win.ShowDialog() == true)
            {
                UpdateStoreBranding();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Ayarlar açılırken hata oluştu: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void UpdateStoreBranding()
    {
        try
        {
            var settings = ThemeService.Current;
            var curVer = UpdateService.CurrentVersion;
            if (TxtBrandTitle != null) TxtBrandTitle.Text = settings.StoreName;
            if (TxtBrandSubtitle != null) TxtBrandSubtitle.Text = settings.StoreSubtitle;
            if (TxtSidebarVersion != null) TxtSidebarVersion.Text = $"v{curVer}";
            var devTag = DatabaseService.IsDevDatabase ? " [DEV DB]" : "";
            Title = $"{settings.StoreName} — {settings.StoreSubtitle} (v{curVer}){devTag}";

            // Kompakt Mod & Açılır/Kapanır Sidebar Genişliği
            ApplySidebarState();

            // Yazı Tipi (Font)
            if (!string.IsNullOrWhiteSpace(settings.AppFontFamily))
            {
                FontFamily = new FontFamily(settings.AppFontFamily);
            }
        }
        catch { }
    }

    private void Dashboard_Click(object s, RoutedEventArgs e) => NavigateToPage<DashboardView>();
    private void Sales_Click(object s, RoutedEventArgs e) => NavigateToPage<SalesView>();
    private void Products_Click(object s, RoutedEventArgs e) => NavigateToPage<ProductsView>();
    private void Warehouse_Click(object s, RoutedEventArgs e) => NavigateToPage<WarehouseView>();
    private void Cari_Click(object s, RoutedEventArgs e) => NavigateToPage<CariView>();
    private void Cash_Click(object s, RoutedEventArgs e) => NavigateToPage<CashView>();
    private void Bank_Click(object s, RoutedEventArgs e) => NavigateToPage<BankView>();
    private void Debts_Click(object s, RoutedEventArgs e)
    {
        try
        {
            NavigateToPage<DebtsView>();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Borç & Finans sayfası yüklenirken hata oluştu:\n{ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
    private void Invoices_Click(object s, RoutedEventArgs e) => NavigateToPage<InvoicesView>();
    private void Reports_Click(object s, RoutedEventArgs e)
    {
        if (_isSidebarCollapsed)
        {
            _isSidebarCollapsed = false;
            ApplySidebarState(animate: true);
        }

        if (MainFrame.Content is ReportsView)
        {
            bool isOpen = ReportsSubMenuPanel.Visibility == Visibility.Visible;
            ReportsSubMenuPanel.Visibility = isOpen ? Visibility.Collapsed : Visibility.Visible;
            ChevronNavReports.Text = isOpen ? "▸" : "▾";
            return;
        }

        NavigateToPage<ReportsView>();
        if (MainFrame.Content is ReportsView rv)
        {
            SyncActiveReportSubmenu(_activeReportSection);
            rv.SelectSectionFromSidebar(_activeReportSection);
        }
    }

    private void ToggleReportsDaily_Click(object s, RoutedEventArgs e)
    {
        bool show = ReportsDailySubPanel.Visibility != Visibility.Visible;
        ReportsDailySubPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ChevronReportsDaily.Text = show ? "▾" : "▸";
        if (show)
        {
            ReportsGeneralSubPanel.Visibility = Visibility.Collapsed;
            ChevronReportsGeneral.Text = "▸";
        }
    }

    private void ToggleReportsGeneral_Click(object s, RoutedEventArgs e)
    {
        bool show = ReportsGeneralSubPanel.Visibility != Visibility.Visible;
        ReportsGeneralSubPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ChevronReportsGeneral.Text = show ? "▾" : "▸";
        if (show)
        {
            ReportsDailySubPanel.Visibility = Visibility.Collapsed;
            ChevronReportsDaily.Text = "▸";
        }
    }

    private void ReportSubItem_Click(object s, RoutedEventArgs e)
    {
        if (s is not Button btn || btn.Tag is not string sectionKey) return;
        _activeReportSection = sectionKey;
        NavigateToPage<ReportsView>();
        SyncActiveReportSubmenu(sectionKey);
        if (MainFrame.Content is ReportsView rv)
        {
            rv.SelectSectionFromSidebar(sectionKey);
        }
    }
    private void Users_Click(object s, RoutedEventArgs e)
    {
        try
        {
            NavigateToPage<UsersView>();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Kullanıcı Yönetimi sayfası yüklenirken hata oluştu:\n{ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
