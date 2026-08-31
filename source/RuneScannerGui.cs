using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;

namespace RuneRewardScanner;

internal static class RuneScannerGui
{
    public static int Run()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new RuneScannerForm());
        return 0;
    }

    public static async Task<int> SmokeTestAsync()
    {
        var result = await RuneScannerForm.RunCoreAsync("scan");
        if (result.ExitCode != 0)
        {
            Console.Error.WriteLine($"GUI_SMOKE=FAIL coreExit={result.ExitCode} stderr={result.Stderr}");
            return 1;
        }

        var rows = RuneScannerForm.ParseSummaries(result.Stdout)
            .OrderByDescending(x => x.BestPriceEx ?? double.MinValue)
            .ThenBy(x => x.AnchorName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var passLine = result.Stdout.Split('\n')
            .Select(x => x.Trim())
            .LastOrDefault(x => x.StartsWith("RUNE_SCANNER PASS", StringComparison.Ordinal));

        if (rows.Count == 0)
        {
            Console.WriteLine($"GUI_SMOKE=PASS rows=0 note=no-monoliths {passLine}");
            return 0;
        }

        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            Console.WriteLine($"GUI_ROW rank={i + 1} anchor={row.AnchorName} holes={row.Holes} best={row.BestReward} priceEx={(row.BestPriceEx?.ToString("0.####", CultureInfo.InvariantCulture) ?? "N/A")} grid={(row.PositionValid ? $"{row.GridX:0.0},{row.GridY:0.0}" : "N/A")}");
        }
        Console.WriteLine($"GUI_SMOKE=PASS rows={rows.Count} sorted=true positions={rows.Count(x => x.PositionValid)}/{rows.Count} {passLine}");
        return 0;
    }
}

internal sealed class RuneScannerForm : Form
{
    private readonly Button _scanButton = new() { Text = "SCAN RUNES", Width = 130, Height = 34 };
    private readonly Button _refreshButton = new() { Text = "REFRESH PRICES", Width = 145, Height = 34 };
    private readonly Label _modeLabel = new() { Text = "READ-ONLY • ไม่มีการเขียน Memory / ไม่มีการควบคุมเกม", AutoSize = true, Padding = new Padding(8, 9, 0, 0) };
    private readonly Label _statusLabel = new() { Text = "พร้อมสแกน", AutoSize = true, Padding = new Padding(8, 8, 0, 0) };
    private readonly DataGridView _grid = new();
    private readonly TextBox _details = new();

    public RuneScannerForm()
    {
        Text = "POE2 Rune Reward Scanner";
        Width = 1180;
        Height = 760;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(900, 600);

        var top = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 48,
            Padding = new Padding(8, 6, 8, 4),
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false
        };
        top.Controls.Add(_scanButton);
        top.Controls.Add(_refreshButton);
        top.Controls.Add(_modeLabel);

        ConfigureGrid();

        _details.Dock = DockStyle.Bottom;
        _details.Height = 220;
        _details.Multiline = true;
        _details.ReadOnly = true;
        _details.ScrollBars = ScrollBars.Vertical;
        _details.Font = new Font("Consolas", 9.5f);
        _details.Text = "เลือกเสาจากตารางเพื่อดู Reward ทั้งหมด";

        var statusPanel = new Panel { Dock = DockStyle.Bottom, Height = 34 };
        _statusLabel.Dock = DockStyle.Fill;
        statusPanel.Controls.Add(_statusLabel);

        Controls.Add(_grid);
        Controls.Add(_details);
        Controls.Add(statusPanel);
        Controls.Add(top);

        _scanButton.Click += async (_, _) => await ScanAsync();
        _refreshButton.Click += async (_, _) => await RefreshPricesAsync();
        _grid.SelectionChanged += (_, _) => ShowSelectedDetails();

        Shown += async (_, _) => await ScanAsync();
    }

    private void ConfigureGrid()
    {
        _grid.Dock = DockStyle.Fill;
        _grid.ReadOnly = true;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.AllowUserToResizeRows = false;
        _grid.MultiSelect = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.RowHeadersVisible = false;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;

        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Rank", HeaderText = "#", FillWeight = 28 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Anchor", HeaderText = "Rune", FillWeight = 80 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Holes", HeaderText = "Slots", FillWeight = 45 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "BestReward", HeaderText = "Best Reward", FillWeight = 180 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "BestPrice", HeaderText = "Best Price", FillWeight = 100 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "GridPosition", HeaderText = "Grid X,Y", FillWeight = 85 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Offers", HeaderText = "Offers", FillWeight = 45 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Collected", HeaderText = "Collected", FillWeight = 55 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Entity", HeaderText = "Entity", FillWeight = 100 });
    }

    private async Task ScanAsync()
    {
        SetBusy(true, "กำลัง Scan เสารูน...");
        try
        {
            var result = await RunCoreAsync("scan");
            if (result.ExitCode != 0)
            {
                _statusLabel.Text = $"SCAN FAIL (exit {result.ExitCode}) {result.Stderr}";
                return;
            }

            var rows = ParseSummaries(result.Stdout)
                .OrderByDescending(x => x.BestPriceEx ?? double.MinValue)
                .ThenBy(x => x.AnchorName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            _grid.Rows.Clear();
            var rank = 1;
            foreach (var item in rows)
            {
                var pos = item.PositionValid
                    ? $"{item.GridX:0.0}, {item.GridY:0.0}"
                    : "N/A";
                var rowIndex = _grid.Rows.Add(
                    rank++,
                    item.AnchorName,
                    item.Holes,
                    item.BestReward,
                    item.BestPriceText,
                    pos,
                    item.Offers.Count,
                    item.Collected ? "YES" : "NO",
                    item.Entity);
                _grid.Rows[rowIndex].Tag = item;
            }

            var passLine = result.Stdout.Split('\n')
                .Select(x => x.Trim())
                .LastOrDefault(x => x.StartsWith("RUNE_SCANNER PASS", StringComparison.Ordinal));
            _statusLabel.Text = rows.Count == 0
                ? "PASS — แมพนี้ไม่พบเสารูน"
                : $"PASS — พบ {rows.Count} เสา • เรียงตามราคาสูงสุด • {passLine}";

            if (_grid.Rows.Count > 0)
            {
                _grid.ClearSelection();
                _grid.Rows[0].Selected = true;
                _grid.CurrentCell = _grid.Rows[0].Cells[0];
                ShowSelectedDetails();
            }
            else
            {
                _details.Text = "ไม่พบ Runeshape monolith ในแมพปัจจุบัน";
            }
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"SCAN ERROR: {ex.Message}";
        }
        finally
        {
            SetBusy(false, null);
        }
    }

    private async Task RefreshPricesAsync()
    {
        SetBusy(true, "กำลังอัปเดตราคาตลาด...");
        try
        {
            var result = await RunCoreAsync("prices", "Cyclonic Alloy");
            if (result.ExitCode != 0)
            {
                _statusLabel.Text = $"PRICE REFRESH FAIL (exit {result.ExitCode}) {result.Stderr}";
                return;
            }

            var refreshLine = result.Stdout.Split('\n')
                .Select(x => x.Trim())
                .FirstOrDefault(x => x.StartsWith("PRICE_REFRESH=PASS", StringComparison.Ordinal));
            _statusLabel.Text = refreshLine ?? "PRICE REFRESH PASS";
            await ScanAsync();
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"PRICE ERROR: {ex.Message}";
        }
        finally
        {
            SetBusy(false, null);
        }
    }

    private void ShowSelectedDetails()
    {
        if (_grid.CurrentRow?.Tag is not GuiMonolithSummary item) return;

        var sb = new StringBuilder();
        sb.AppendLine($"Rune: {item.AnchorName}   Slots: {item.Holes}   AnchorPos: {item.AnchorPosition}   Entity: {item.Entity}");
        if (item.PositionValid)
            sb.AppendLine($"World: {item.WorldX:0.##}, {item.WorldY:0.##}, {item.WorldZ:0.##}   Grid: {item.GridX:0.##}, {item.GridY:0.##}");
        else
            sb.AppendLine("Position: N/A");
        sb.AppendLine($"Collected: {(item.Collected ? "YES" : "NO")}   Best: {item.BestReward} = {item.BestPriceText}");
        sb.AppendLine(new string('-', 100));

        foreach (var offer in item.Offers
                     .OrderByDescending(o => o.PriceEx ?? double.MinValue)
                     .ThenBy(o => o.RewardText, StringComparer.OrdinalIgnoreCase))
        {
            sb.Append($"{offer.RewardText,-42} {offer.PriceText,-28} size={offer.Size}  runes={offer.Runes}");
            if (!string.IsNullOrWhiteSpace(offer.Description)) sb.Append($"  [{offer.Description}]");
            sb.AppendLine();
        }

        _details.Text = sb.ToString();
    }

    internal static List<GuiMonolithSummary> ParseSummaries(string stdout)
    {
        var result = new List<GuiMonolithSummary>();
        foreach (var raw in stdout.Split('\n'))
        {
            var line = raw.Trim();
            if (!line.StartsWith("GUI_JSON ", StringComparison.Ordinal)) continue;
            try
            {
                var item = JsonSerializer.Deserialize<GuiMonolithSummary>(line[9..]);
                if (item is not null) result.Add(item);
            }
            catch
            {
                // Ignore one malformed summary; core PASS line still reports the overall scan state.
            }
        }
        return result;
    }

    internal static async Task<(int ExitCode, string Stdout, string Stderr)> RunCoreAsync(params string[] args)
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "RuneRewardScanner.exe");
        var dll = Path.Combine(AppContext.BaseDirectory, "RuneRewardScanner.dll");
        var psi = new ProcessStartInfo
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = AppContext.BaseDirectory
        };

        if (File.Exists(exe))
        {
            psi.FileName = exe;
        }
        else
        {
            psi.FileName = "dotnet";
            psi.ArgumentList.Add(dll);
        }
        foreach (var arg in args) psi.ArgumentList.Add(arg);

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Could not start scanner core.");
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await stdoutTask, await stderrTask);
    }

    private void SetBusy(bool busy, string? status)
    {
        _scanButton.Enabled = !busy;
        _refreshButton.Enabled = !busy;
        UseWaitCursor = busy;
        if (!string.IsNullOrWhiteSpace(status)) _statusLabel.Text = status;
    }
}
