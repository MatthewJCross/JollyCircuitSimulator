using System.Windows;
using System.Windows.Input;

namespace JollyCircuitSimulator
{
    public partial class MainWindow : Window
    {

        
        public MainWindow()
        {
            InitializeComponent();
            DataContext = new ViewModels.MainViewModel();
            Closed += (_,_) => (DataContext as ViewModels.MainViewModel)?.CloseAudio();
            StateChanged += MainWindow_StateChanged;
            UpdateWindowButtons();
        }



        private Point toolOrigin;
        private string? dragKind;
        private void ToolDown(object sender, MouseButtonEventArgs e)
        {
            toolOrigin=e.GetPosition(this); dragKind=null;
            if(sender is System.Windows.Controls.ListBox list && e.OriginalSource is DependencyObject source && System.Windows.Controls.ItemsControl.ContainerFromElement(list,source) is System.Windows.Controls.ListBoxItem item) dragKind=item.Content as string;
        }
        private void ToolMove(object sender, MouseEventArgs e)
        {
            if(e.LeftButton!=MouseButtonState.Pressed || dragKind==null || dragKind=="Select" || dragKind=="Wire") return;
            var delta=e.GetPosition(this)-toolOrigin;
            if(Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance) return;
            var kind=dragKind; dragKind=null; DragDrop.DoDragDrop((DependencyObject)sender,new DataObject("CircuitComponent",kind),DragDropEffects.Copy);
        }

        #region Window Commands
        private void CommandBinding_CanExecute(object sender, CanExecuteRoutedEventArgs e)
        {
            e.CanExecute = true;
            e.Handled = true;
        }

        private void CommandBinding_Executed_Close(object sender, ExecutedRoutedEventArgs e)
        {
            SystemCommands.CloseWindow(this);
        }

        private void CommandBinding_Executed_Minimize(object sender, ExecutedRoutedEventArgs e)
        {
            SystemCommands.MinimizeWindow(this);
        }

        private void CommandBinding_Executed_Maximize(object sender, ExecutedRoutedEventArgs e)
        {
            SystemCommands.MaximizeWindow(this);
        }

        private void CommandBinding_Executed_Restore(object sender, ExecutedRoutedEventArgs e)
        {
            SystemCommands.RestoreWindow(this);
        }
        #endregion

        #region Window State
        private void MainWindow_StateChanged(object? sender, EventArgs e)
        {
            UpdateWindowButtons();
        }

        private void UpdateWindowButtons()
        {
            if (WindowState == WindowState.Maximized)
            {
                MaximizeButton.Visibility = Visibility.Collapsed;
                RestoreButton.Visibility = Visibility.Visible;
            }
            else
            {
                MaximizeButton.Visibility = Visibility.Visible;
                RestoreButton.Visibility = Visibility.Collapsed;
            }
        }
        #endregion

        #region Status Bar
        public void SetStatus(string message)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.Invoke(() => SetStatus(message));
                return;
            }

            StatusText.Text = message;
        }
        #endregion
    }
}
