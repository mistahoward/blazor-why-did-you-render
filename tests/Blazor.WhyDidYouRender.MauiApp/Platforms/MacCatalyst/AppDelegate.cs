using Foundation;
using UIKit;

namespace Blazor.WhyDidYouRender.MauiChecks;

/// <summary>Where MAUI starts from on a Mac.</summary>
[Register("AppDelegate")]
public sealed class AppDelegate : MauiUIApplicationDelegate
{
	private static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));

	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}

/// <summary>Info.plist names it.</summary>
[Register("SceneDelegate")]
public sealed class SceneDelegate : MauiUISceneDelegate;
