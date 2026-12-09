// Created on 2026-09-08 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System.Windows;
using TinyFFR.Tests.Nupkg.Wpf.ViewModels;
using TinyFFR.Tests.Nupkg.Wpf.Views;

namespace TinyFFR.Tests.Nupkg.Wpf;

public partial class App : Application {
	protected override void OnStartup(StartupEventArgs e) {
		base.OnStartup(e);

		new MainWindow { DataContext = new MainViewModel() }.Show();
	}
}
