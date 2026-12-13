using System.Windows;
namespace Ember;

public partial class MainWindow : Window
{
    public MainWindow() : this(null, null, null) { }
    public MainWindow(Profile? configuration, Journal? store, Router? backend)
    {
        if (store != null) journal = store;
        if (backend != null) router = backend;
        Theme.Install();
        InitializeComponent();
        WireViews();
        StartOverlay(configuration);
    }
}
