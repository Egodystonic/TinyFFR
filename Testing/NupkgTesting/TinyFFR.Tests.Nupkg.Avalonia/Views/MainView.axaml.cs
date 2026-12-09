using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using TinyFFR.Tests.Nupkg.Avalonia.ViewModels;

namespace TinyFFR.Tests.Nupkg.Avalonia.Views;

public partial class MainView : UserControl
{
    public MainView()
    {
        InitializeComponent();

        DataContextChanged += (_, _) => (DataContext as MainViewModel)?.SetInputSource(SceneView);
    }
}
