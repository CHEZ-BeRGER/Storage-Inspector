using System.Globalization;
using System.Diagnostics;
using System.ComponentModel;
using System.Windows.Forms;

namespace StorageInspector;

internal sealed class MainForm : Form
{
    private readonly TextBox _folderPath = new();
    private readonly NumericUpDown _topCount = new();
    private readonly Button _scanButton = new();
    private readonly Button _cancelButton = new();
    private readonly DataGridView _filesGrid = CreateGrid();
    private readonly DataGridView _memoryGrid = CreateGrid();
    private readonly DataGridView _cpuGrid = CreateGrid();
    private readonly ToolStripStatusLabel _statusLabel = new("Ready.");
    private readonly ToolStripProgressBar _progressBar = new() { Visible = false, Width = 140 };
    private CancellationTokenSource? _scanCancellation;

    public MainForm(string? initialRoot, int initialTopCount)
    {
        Text = "Storage Inspector";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(820, 560);
        Size = new Size(1100, 720);
        Font = new Font("Segoe UI", 9F);
        BackColor = Color.FromArgb(248, 249, 251);

        _folderPath.Text = initialRoot ?? string.Empty;
        _folderPath.PlaceholderText = "Leave blank to scan all ready fixed drives";
        _folderPath.Width = 310;

        _topCount.Minimum = 1;
        _topCount.Maximum = 1000;
        _topCount.Value = initialTopCount;
        _topCount.Width = 72;

        ConfigureGrids();
        BuildLayout();

        _scanButton.Click += async (_, _) => await ScanAsync();
        _cancelButton.Click += (_, _) => _scanCancellation?.Cancel();
        _filesGrid.CellDoubleClick += (_, e) => OpenFileLocation(e.RowIndex);
        FormClosed += (_, _) => _scanCancellation?.Cancel();
    }

    private void BuildLayout()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(18, 12, 18, 0),
            BackColor = BackColor
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 126));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        Controls.Add(layout);

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = BackColor
        };
        header.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        header.RowStyles.Add(new RowStyle(SizeType.Absolute, 27));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var title = new Label
        {
            Text = "Storage Inspector",
            Font = new Font("Segoe UI Semibold", 18F),
            ForeColor = Color.FromArgb(32, 44, 60),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        var subtitle = new Label
        {
            Text = "Find large files and resource-heavy apps. Double-click a file to locate it in File Explorer.",
            ForeColor = Color.FromArgb(85, 98, 115),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        header.Controls.Add(title, 0, 0);
        header.Controls.Add(subtitle, 0, 1);
        header.Controls.Add(BuildControlsRow(), 0, 2);
        layout.Controls.Add(header, 0, 0);

        var tabs = new TabControl { Dock = DockStyle.Fill };
        var filesTab = new TabPage("Largest files");
        var memoryTab = new TabPage("Memory");
        var cpuTab = new TabPage("CPU");
        filesTab.Controls.Add(_filesGrid);
        memoryTab.Controls.Add(_memoryGrid);
        cpuTab.Controls.Add(_cpuGrid);
        tabs.TabPages.AddRange([filesTab, memoryTab, cpuTab]);
        layout.Controls.Add(tabs, 0, 1);

        var status = new StatusStrip { Dock = DockStyle.Fill, SizingGrip = false };
        _statusLabel.Spring = true;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        status.Items.Add(_statusLabel);
        status.Items.Add(_progressBar);
        layout.Controls.Add(status, 0, 2);
    }

    private Control BuildControlsRow()
    {
        var controls = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            WrapContents = false,
            AutoScroll = true,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(0, 5, 0, 0)
        };
        controls.Controls.Add(new Label
        {
            Text = "Folder (blank = all fixed drives):",
            AutoSize = true,
            Margin = new Padding(0, 8, 8, 0)
        });
        controls.Controls.Add(_folderPath);

        var browseButton = new Button { Text = "Browse...", AutoSize = true };
        browseButton.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "Choose a folder to scan",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = false
            };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                _folderPath.Text = dialog.SelectedPath;
            }
        };
        controls.Controls.Add(browseButton);
        controls.Controls.Add(new Label
        {
            Text = "Top files:",
            AutoSize = true,
            Margin = new Padding(8, 8, 4, 0)
        });
        controls.Controls.Add(_topCount);

        _scanButton.Text = "Scan";
        _scanButton.AutoSize = true;
        _scanButton.Margin = new Padding(12, 1, 4, 0);
        _scanButton.BackColor = Color.FromArgb(0, 103, 192);
        _scanButton.ForeColor = Color.White;
        _scanButton.FlatStyle = FlatStyle.Flat;
        _scanButton.FlatAppearance.BorderSize = 0;
        controls.Controls.Add(_scanButton);

        _cancelButton.Text = "Cancel";
        _cancelButton.AutoSize = true;
        _cancelButton.Enabled = false;
        controls.Controls.Add(_cancelButton);
        return controls;
    }

    private void ConfigureGrids()
    {
        _filesGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Size",
            HeaderText = "Size",
            FillWeight = 15,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _filesGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Path",
            HeaderText = "File location",
            FillWeight = 65,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _filesGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Reason",
            HeaderText = "Why it is listed",
            FillWeight = 20,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });

        foreach (var grid in new[] { _memoryGrid, _cpuGrid })
        {
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Process",
                HeaderText = "Process",
                FillWeight = 60,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Pid",
                HeaderText = "PID",
                FillWeight = 15,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
            var metricColumn = new DataGridViewTextBoxColumn
            {
                Name = "Metric",
                HeaderText = ReferenceEquals(grid, _memoryGrid) ? "Working set" : "CPU",
                FillWeight = 25,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            grid.Columns.Add(metricColumn);
        }
    }

    private async Task ScanAsync()
    {
        var root = string.IsNullOrWhiteSpace(_folderPath.Text) ? null : _folderPath.Text.Trim();
        if (root is not null && !Directory.Exists(root))
        {
            MessageBox.Show(
                this,
                "That folder could not be found. Choose an existing folder or leave the field blank to scan fixed drives.",
                "Folder not found",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            _folderPath.Focus();
            return;
        }

        var scanCancellation = new CancellationTokenSource();
        _scanCancellation = scanCancellation;
        _scanButton.Enabled = false;
        _cancelButton.Enabled = true;
        _progressBar.Visible = true;
        _progressBar.Style = ProgressBarStyle.Marquee;
        _statusLabel.Text = "Starting scan...";

        var progress = new Progress<string>(message => _statusLabel.Text = message);
        try
        {
            var result = await Task.Run(
                () => StorageScanner.Scan(root, (int)_topCount.Value, progress, scanCancellation.Token),
                scanCancellation.Token);

            if (IsDisposed)
            {
                return;
            }
            DisplayResults(result);
            var roots = string.Join(", ", result.Roots);
            _statusLabel.Text =
                $"Complete: scanned {roots}; listed {result.LargestFiles.Count} files; " +
                $"skipped {result.SkippedEntries} entries in {result.Duration.TotalSeconds:0.0} seconds.";
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed)
            {
                _statusLabel.Text = "Scan cancelled. The previous results are unchanged.";
            }
        }
        catch (InvalidOperationException exception)
        {
            if (!IsDisposed)
            {
                ShowScanError(exception.Message);
            }
        }
        catch (IOException exception)
        {
            if (!IsDisposed)
            {
                ShowScanError($"A storage error occurred: {exception.Message}");
            }
        }
        catch (UnauthorizedAccessException exception)
        {
            if (!IsDisposed)
            {
                ShowScanError($"Access was denied: {exception.Message}");
            }
        }
        finally
        {
            scanCancellation.Dispose();
            if (ReferenceEquals(_scanCancellation, scanCancellation))
            {
                _scanCancellation = null;
            }
            if (!IsDisposed)
            {
                _scanButton.Enabled = true;
                _cancelButton.Enabled = false;
                _progressBar.Visible = false;
                _progressBar.Style = ProgressBarStyle.Blocks;
            }
        }
    }

    private void DisplayResults(ScanResult result)
    {
        _filesGrid.Rows.Clear();
        foreach (var file in result.LargestFiles)
        {
            _filesGrid.Rows.Add(StorageScanner.FormatBytes(file.Size), file.Path, file.Reason);
        }

        _memoryGrid.Rows.Clear();
        foreach (var process in result.Processes.OrderByDescending(process => process.WorkingSetBytes).Take(20))
        {
            _memoryGrid.Rows.Add(
                process.Name,
                process.Id.ToString(CultureInfo.InvariantCulture),
                StorageScanner.FormatBytes(process.WorkingSetBytes));
        }

        _cpuGrid.Rows.Clear();
        foreach (var process in result.Processes.OrderByDescending(process => process.CpuPercent).Take(20))
        {
            _cpuGrid.Rows.Add(
                process.Name,
                process.Id.ToString(CultureInfo.InvariantCulture),
                $"{process.CpuPercent:0.0}%");
        }
    }

    private void ShowScanError(string message)
    {
        _statusLabel.Text = "Scan could not be completed.";
        MessageBox.Show(this, message, "Scan error", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    private void OpenFileLocation(int rowIndex)
    {
        if (rowIndex < 0 || _filesGrid.Rows[rowIndex].Cells["Path"].Value is not string path)
        {
            return;
        }

        if (!File.Exists(path))
        {
            MessageBox.Show(
                this,
                "This file is no longer available at its scanned location.",
                "File not found",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{path}\"",
                UseShellExecute = true
            });
        }
        catch (Win32Exception exception)
        {
            MessageBox.Show(
                this,
                $"File Explorer could not be opened: {exception.Message}",
                "Unable to open location",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        catch (InvalidOperationException exception)
        {
            MessageBox.Show(
                this,
                $"File Explorer could not be opened: {exception.Message}",
                "Unable to open location",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private static DataGridView CreateGrid()
    {
        return new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.None,
            MultiSelect = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText
        };
    }
}
