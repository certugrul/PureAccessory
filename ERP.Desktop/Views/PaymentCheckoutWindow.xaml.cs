using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ERP.Desktop.Models;
using ERP.Desktop.Services;

namespace ERP.Desktop.Views;

public partial class PaymentCheckoutWindow : Window
{
    private readonly decimal _grandTotal;
    private readonly CultureInfo _trCulture = CultureInfo.GetCultureInfo("tr-TR");
    private bool _isUpdatingSplit = false;
    private bool _cariLoaded = false;

    public string SelectedPaymentType { get; private set; } = "Nakit";
    public decimal CashAmount { get; private set; }
    public decimal CardAmount { get; private set; }
    public int? SelectedCustomerId { get; private set; }

    public PaymentCheckoutWindow(decimal grandTotal, int itemCount, int totalQuantity)
    {
        InitializeComponent();
        _grandTotal = Math.Round(Math.Max(0m, grandTotal), 2);
        TxtGrandTotal.Text = $"₺{_grandTotal:N2}";
        TxtOrderSummary.Text = $"{itemCount} Kalem · {totalQuantity} Adet Ürün";

        Loaded += async (s, e) => await LoadCariAccountsIfNeededAsync();
    }

    private async Task LoadCariAccountsIfNeededAsync()
    {
        if (_cariLoaded) return;
        _cariLoaded = true;
        try
        {
            var cariService = new CariService();
            var accounts = await cariService.GetAllAccountsAsync();
            var list = new List<CariAccount>
            {
                new CariAccount { Id = 0, Name = "(Müşteri seçmeden kaydet)" }
            };
            list.AddRange(accounts);
            CmbCariAccount.ItemsSource = list;
            CmbCariAccount.SelectedIndex = 0;
        }
        catch
        {
            // Cari listesi yüklenemese bile satış akışı engellenmez
        }
    }

    private void PaymentMethod_Changed(object sender, RoutedEventArgs e)
    {
        if (PanelSplit == null || PanelCari == null) return;

        bool isSplit = RbPaySplit.IsChecked == true;
        bool isOnAccount = RbPayOnAccount.IsChecked == true;

        PanelSplit.Visibility = isSplit ? Visibility.Visible : Visibility.Collapsed;
        PanelCari.Visibility = isOnAccount ? Visibility.Visible : Visibility.Collapsed;

        if (isSplit)
        {
            if (string.IsNullOrWhiteSpace(TxtSplitCash.Text) && string.IsNullOrWhiteSpace(TxtSplitCard.Text))
            {
                ApplyFiftyFifty();
            }
            else
            {
                UpdateSplitStatus();
            }
            Dispatcher.BeginInvoke(() =>
            {
                TxtSplitCash.Focus();
                TxtSplitCash.SelectAll();
            });
        }
    }

    private void ApplyFiftyFifty()
    {
        _isUpdatingSplit = true;
        try
        {
            decimal half = Math.Round(_grandTotal / 2m, 2);
            decimal other = Math.Round(Math.Max(0m, _grandTotal - half), 2);
            TxtSplitCash.Text = half.ToString("N2", _trCulture);
            TxtSplitCard.Text = other.ToString("N2", _trCulture);
        }
        finally
        {
            _isUpdatingSplit = false;
            UpdateSplitStatus();
        }
    }

    private void SplitFiftyFifty_Click(object sender, RoutedEventArgs e) => ApplyFiftyFifty();

    private void SplitReset_Click(object sender, RoutedEventArgs e)
    {
        _isUpdatingSplit = true;
        try
        {
            TxtSplitCash.Text = string.Empty;
            TxtSplitCard.Text = string.Empty;
        }
        finally
        {
            _isUpdatingSplit = false;
            UpdateSplitStatus();
            TxtSplitCash.Focus();
        }
    }

    private void TxtSplitCash_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isUpdatingSplit || TxtSplitCard == null) return;

        _isUpdatingSplit = true;
        try
        {
            if (string.IsNullOrWhiteSpace(TxtSplitCash.Text))
            {
                TxtSplitCard.Text = _grandTotal.ToString("N2", _trCulture);
            }
            else
            {
                decimal cash = NumberParser.ParseDecimalSafe(TxtSplitCash.Text);
                if (cash < 0m) cash = 0m;
                if (cash > _grandTotal) cash = _grandTotal;
                decimal remainCard = Math.Round(_grandTotal - cash, 2);
                TxtSplitCard.Text = remainCard.ToString("N2", _trCulture);
            }
        }
        finally
        {
            _isUpdatingSplit = false;
            UpdateSplitStatus();
        }
    }

    private void TxtSplitCard_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isUpdatingSplit || TxtSplitCash == null) return;

        _isUpdatingSplit = true;
        try
        {
            if (string.IsNullOrWhiteSpace(TxtSplitCard.Text))
            {
                TxtSplitCash.Text = _grandTotal.ToString("N2", _trCulture);
            }
            else
            {
                decimal card = NumberParser.ParseDecimalSafe(TxtSplitCard.Text);
                if (card < 0m) card = 0m;
                if (card > _grandTotal) card = _grandTotal;
                decimal remainCash = Math.Round(_grandTotal - card, 2);
                TxtSplitCash.Text = remainCash.ToString("N2", _trCulture);
            }
        }
        finally
        {
            _isUpdatingSplit = false;
            UpdateSplitStatus();
        }
    }

    private void UpdateSplitStatus()
    {
        if (BadgeSplitStatus == null || TxtSplitStatus == null) return;

        decimal cash = NumberParser.ParseDecimalSafe(TxtSplitCash.Text);
        decimal card = NumberParser.ParseDecimalSafe(TxtSplitCard.Text);
        decimal diff = _grandTotal - (cash + card);

        if (cash > 0m && card > 0m && Math.Abs(diff) < 0.01m)
        {
            BadgeSplitStatus.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#ECFDF5"));
            BadgeSplitStatus.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#A7F3D0"));
            TxtSplitStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1F6F50"));
            TxtSplitStatus.Text = $"Dengeli: ₺{cash:N2} Nakit + ₺{card:N2} Kredi Kartı";
        }
        else if (cash <= 0m || card <= 0m)
        {
            BadgeSplitStatus.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FEF3C7"));
            BadgeSplitStatus.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FDE68A"));
            TxtSplitStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#92400E"));
            TxtSplitStatus.Text = "Parçalı ödeme için hem Nakit hem Kart tutarı 0'dan büyük olmalıdır";
        }
        else
        {
            BadgeSplitStatus.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FEF2F2"));
            BadgeSplitStatus.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FECACA"));
            TxtSplitStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#B53D2B"));
            TxtSplitStatus.Text = diff > 0
                ? $"Kalan Eksik: ₺{diff:N2} (Toplam: ₺{_grandTotal:N2})"
                : $"Fazla Girildi: +₺{Math.Abs(diff):N2} (Toplam: ₺{_grandTotal:N2})";
        }
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        if (RbPayCash.IsChecked == true)
        {
            SelectedPaymentType = "Nakit";
            CashAmount = _grandTotal;
            CardAmount = 0m;
            SelectedCustomerId = null;
        }
        else if (RbPayCard.IsChecked == true)
        {
            SelectedPaymentType = "Kredi Kartı";
            CashAmount = 0m;
            CardAmount = _grandTotal;
            SelectedCustomerId = null;
        }
        else if (RbPaySplit.IsChecked == true)
        {
            decimal cash = Math.Round(NumberParser.ParseDecimalSafe(TxtSplitCash.Text), 2);
            decimal card = Math.Round(NumberParser.ParseDecimalSafe(TxtSplitCard.Text), 2);

            if (cash <= 0m || card <= 0m || Math.Abs((cash + card) - _grandTotal) >= 0.01m)
            {
                MessageBox.Show(
                    $"Parçalı ödeme tutarları geçerli değil!\n\n" +
                    $"• Genel Toplam : ₺{_grandTotal:N2}\n" +
                    $"• Girilen Nakit: ₺{cash:N2}\n" +
                    $"• Girilen Kart : ₺{card:N2}\n\n" +
                    "Her iki tutar 0'dan büyük olmalı ve toplamları genel toplama eşit olmalıdır.",
                    "Parçalı Ödeme Kontrolü", MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtSplitCash.Focus();
                return;
            }

            SelectedPaymentType = "Parçalı";
            CashAmount = cash;
            CardAmount = Math.Round(_grandTotal - cash, 2);
            SelectedCustomerId = null;
        }
        else if (RbPayOnAccount.IsChecked == true)
        {
            SelectedPaymentType = "Veresiye";
            CashAmount = 0m;
            CardAmount = 0m;
            if (CmbCariAccount.SelectedValue is int cid && cid > 0)
            {
                SelectedCustomerId = cid;
            }
            else
            {
                SelectedCustomerId = null;
            }
        }

        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Cancel_Click(sender, e);
            return;
        }

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            Confirm_Click(sender, e);
            return;
        }

        // Sayısal giriş kutularındayken 1-4 kısayolu ödeme türünü değiştirmesin
        if (Keyboard.FocusedElement is TextBox) return;

        if (e.Key is Key.D1 or Key.NumPad1)
        {
            RbPayCash.IsChecked = true;
            e.Handled = true;
        }
        else if (e.Key is Key.D2 or Key.NumPad2)
        {
            RbPayCard.IsChecked = true;
            e.Handled = true;
        }
        else if (e.Key is Key.D3 or Key.NumPad3)
        {
            RbPaySplit.IsChecked = true;
            e.Handled = true;
        }
        else if (e.Key is Key.D4 or Key.NumPad4)
        {
            RbPayOnAccount.IsChecked = true;
            e.Handled = true;
        }
    }
}
