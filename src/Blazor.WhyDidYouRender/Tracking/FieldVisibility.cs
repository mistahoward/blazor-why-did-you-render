using System.Runtime.CompilerServices;
using System.Text;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// Whether reflection shows the fields that code uses. Native AOT compiles a field and drops what reflection needs to
/// find it, so a class that changes in place looks like one that can't, and renders that show the change look avoidable.
/// The IL trimmer is no problem: it only removes a field no code uses, and then there's nothing to miss.
/// </summary>
internal static class FieldVisibility
{
	/// <summary>
	/// It takes both. An app can run without dynamic code and still show its fields, as one with <c>PublishAot</c> in its
	/// project does under <c>dotnet run</c>, so that alone mustn't turn tracking off.
	/// </summary>
	public static bool AreFieldsHidden { get; } = !RuntimeFeature.IsDynamicCodeSupported && IsTrueOrThrows(IsAChangedObjectCalledImmutable);

	/// <summary>
	/// If reflection throws here, it can't be trusted to show a component's fields either, so tracking is off. Letting it
	/// out would keep the app from starting.
	/// </summary>
	internal static bool IsTrueOrThrows(Func<bool> check)
	{
		try
		{
			return check();
		}
		catch (Exception)
		{
			return true;
		}
	}

	/// <summary>
	/// Asks the comparer about two objects that have just changed in place. The types go through a parameter without
	/// <c>DynamicallyAccessedMembers</c>, as the app's own do, so the compiler keeps no more of them than of those. One is
	/// .NET's, because with <c>TrimMode</c> partial Native AOT keeps all of this library and still strips .NET's types.
	/// </summary>
	internal static bool IsAChangedObjectCalledImmutable()
	{
		var probe = new Probe();
		probe.Change();
		var text = new StringBuilder().Append(probe.Changes);
		return text.Length > 0 && (ValueComparer.CannotChangeInPlace(probe.GetType()) || ValueComparer.CannotChangeInPlace(text.GetType()));
	}

	/// <summary>The method above writes and reads its field, so a trimmer that keeps the method keeps the field.</summary>
	private sealed class Probe
	{
		private int _changes;

		public int Changes => _changes;

		public void Change() => _changes++;
	}
}
