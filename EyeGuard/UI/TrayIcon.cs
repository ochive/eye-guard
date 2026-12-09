using System.Drawing;
using System.Windows.Forms;
using EyeGuard.Core;

namespace EyeGuard.UI
{
    public class TrayIcon : IDisposable
    {
        private NotifyIcon _notifyIcon = null!;
        private ContextMenuStrip _contextMenu = null!;
        private ToolStripMenuItem _autoStartItem = null!;
        private Icon? _icon;

        public event EventHandler? ShowMainWindow;
        public event EventHandler? ExitApplication;
        public event EventHandler? PauseTimer;
        public event EventHandler? ImmediateRest;
        public event EventHandler<bool>? AutoStartToggleRequested;

        public TrayIcon()
        {
            InitializeTrayIcon();
            InitializeContextMenu();
        }

        private void InitializeTrayIcon()
        {
            _icon = TryLoadApplicationIcon();

            _notifyIcon = new NotifyIcon
            {
                Text = AppSettings.ProductName,
                Icon = _icon ?? SystemIcons.Application,
                Visible = true
            };

            // 双击托盘图标显示主窗口
            _notifyIcon.DoubleClick += (sender, e) => ShowMainWindow?.Invoke(this, EventArgs.Empty);
        }

        private void InitializeContextMenu()
        {
            _contextMenu = new ContextMenuStrip();

            // 添加菜单项
            var showMainWindowItem = _contextMenu.Items.Add("显示主窗口");
            showMainWindowItem.Click += (sender, e) => ShowMainWindow?.Invoke(this, EventArgs.Empty);

            _autoStartItem = new ToolStripMenuItem("开机启动") { CheckOnClick = true };
            _autoStartItem.Click += (sender, e) => AutoStartToggleRequested?.Invoke(this, _autoStartItem.Checked);
            _contextMenu.Items.Add(_autoStartItem);

            _contextMenu.Items.Add(new ToolStripSeparator());

            var pauseItem = _contextMenu.Items.Add("推迟休息");
            pauseItem.Click += (sender, e) => PauseTimer?.Invoke(this, EventArgs.Empty);

            var immediateRestItem = _contextMenu.Items.Add("立即休息");
            immediateRestItem.Click += (sender, e) => ImmediateRest?.Invoke(this, EventArgs.Empty);

            _contextMenu.Items.Add(new ToolStripSeparator());

            var exitItem = _contextMenu.Items.Add("退出");
            exitItem.Click += (sender, e) => ExitApplication?.Invoke(this, EventArgs.Empty);

            _notifyIcon.ContextMenuStrip = _contextMenu;
        }

        public void UpdateStatus(string status)
        {
            _notifyIcon.Text = $"{AppSettings.ProductName} - {status}";
        }

        public void SetAutoStartState(bool enabled)
        {
            _autoStartItem.Checked = enabled;
        }

        public void Dispose()
        {
            _notifyIcon?.Dispose();
            _contextMenu?.Dispose();
            _icon?.Dispose();
        }

        private static Icon? TryLoadApplicationIcon()
        {
            try
            {
                return Icon.ExtractAssociatedIcon(System.Windows.Forms.Application.ExecutablePath);
            }
            catch
            {
                return null;
            }
        }
    }
}
