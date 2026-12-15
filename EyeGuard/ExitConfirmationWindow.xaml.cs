using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace EyeGuard
{
    public partial class ExitConfirmationWindow : Window
    {
        public enum ExitOption
        {
            ExitCompletely,
            TemporaryExit10Minutes,
            TemporaryExit15Minutes,
            TemporaryExit20Minutes,
            TemporaryExit1Hour
        }

        public event EventHandler<ExitOption>? ExitConfirmed;

        public ExitConfirmationWindow()
        {
            InitializeComponent();
        }

        private void OKButton_Click(object sender, RoutedEventArgs e)
        {
            var selectedOption = GetSelectedExitOption();
            ExitConfirmed?.Invoke(this, selectedOption);
            Close();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }

        private ExitOption GetSelectedExitOption()
        {
            if (ExitOptionComboBox.SelectedItem is ComboBoxItem { Tag: string tag } &&
                Enum.TryParse<ExitOption>(tag, out var option))
            {
                return option;
            }

            // 兜底使用较安全的暂时关闭选项，避免误选“完全关闭退出”。
            return ExitOption.TemporaryExit1Hour;
        }
    }
}
