using System.Windows;
using VoidMemoryControl.App.ViewModels;

namespace VoidMemoryControl.App;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
