using Android.App;
using Android.Runtime;

namespace Blazor.WhyDidYouRender.MauiChecks;

/// <summary>Where MAUI starts from on Android.</summary>
[Application]
public sealed class MainApplication(IntPtr handle, JniHandleOwnership ownership) : MauiApplication(handle, ownership)
{
	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}

/// <summary>It has a fixed name because the workflow starts it by name.</summary>
[Activity(Name = "com.mistahoward.whydidyourender.checks.MainActivity", Theme = "@style/Maui.SplashTheme", MainLauncher = true)]
public sealed class MainActivity : MauiAppCompatActivity;
