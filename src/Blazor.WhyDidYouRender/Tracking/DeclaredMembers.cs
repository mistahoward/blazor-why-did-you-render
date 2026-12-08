using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// The instance members a type declares itself, private ones included. The types are the app's and those of the values
/// it uses, known only when it runs, so no annotation here can have the trimmer keep their members. Each method says what
/// it means when one is gone.
/// </summary>
internal static class DeclaredMembers
{
	private const BindingFlags DeclaredInstance =
		BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

	private const string FieldsAreSafe =
		"The trimmer only removes a field that no code reads or writes. A component can't show one, so there's nothing to compare.";

	private const string PropertiesAreKeptOrDocumented =
		"Blazor has the trimmer keep every property of a component that the trimmed app creates in a way the trimmer can follow, like with a "
		+ "tag. From any other, like a page, it can remove a [TrackState] property that only the tracker reads, if the assembly is trimmed. If "
		+ "that stands for something the tracker can't see otherwise, a render that shows a change there is called avoidable, which is wrong. "
		+ "The library can't prevent it: docs/how-it-works.md says what an app or a library can do, under \"Trimmed apps and Native AOT\". "
		+ "Any other property the trimmer removes is one no code calls.";

	private const string ConstructorsAreSafe =
		"This looks for [IgnoreState] on a primary constructor's parameter, and creating the class runs that constructor, so it's kept. "
		+ "Without the parameter's name the mark isn't found, and the parameter counts as one the tracker can't see into.";

	[UnconditionalSuppressMessage("Trimming", "IL2070", Justification = FieldsAreSafe)]
	public static FieldInfo[] Fields(Type type) => type.GetFields(DeclaredInstance);

	[UnconditionalSuppressMessage("Trimming", "IL2070", Justification = FieldsAreSafe)]
	public static FieldInfo? Field(Type type, string name) => type.GetField(name, DeclaredInstance);

	[UnconditionalSuppressMessage("Trimming", "IL2070", Justification = PropertiesAreKeptOrDocumented)]
	public static PropertyInfo[] Properties(Type type) => type.GetProperties(DeclaredInstance);

	/// <summary>An indexer can have the same name, so it only looks for one without arguments.</summary>
	[UnconditionalSuppressMessage("Trimming", "IL2070", Justification = PropertiesAreKeptOrDocumented)]
	public static PropertyInfo? Property(Type type, string name) =>
		type.GetProperty(name, DeclaredInstance, null, null, Type.EmptyTypes, null);

	[UnconditionalSuppressMessage("Trimming", "IL2070", Justification = ConstructorsAreSafe)]
	public static ConstructorInfo[] Constructors(Type type) => type.GetConstructors(DeclaredInstance);
}
