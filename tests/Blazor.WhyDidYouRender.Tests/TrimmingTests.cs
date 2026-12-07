using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Blazor.WhyDidYouRender.Aspire;
using Blazor.WhyDidYouRender.Components;
using Microsoft.AspNetCore.Components;

namespace Blazor.WhyDidYouRender.Tests;

/// <summary>
/// Blazor finds pages by reflection and sets their services and parameters the same way, so the trimmer doesn't see a
/// setter in use and removes it. The page then can't be created. Nothing is trimmed here, so this checks what tells the
/// trimmer to keep them.
/// </summary>
public class TrimmingTests
{
	private const DynamicallyAccessedMemberTypes AllProperties =
		DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.NonPublicProperties;

	[Fact]
	public void Every_constructor_of_a_component_keeps_the_properties_Blazor_sets()
	{
		Assembly[] libraries = [typeof(TrackedComponentBase).Assembly, typeof(WhyDidYouRenderTelemetryExtensions).Assembly];
		var components = libraries
			.SelectMany(library => library.GetTypes())
			.Where(type => typeof(IComponent).IsAssignableFrom(type))
			.ToList();
		var constructors = components.SelectMany(type =>
			type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
		);

		Assert.Contains(typeof(TrackedComponentBase), components);
		Assert.All(
			constructors,
			constructor =>
				Assert.Contains(
					constructor.GetCustomAttributes<DynamicDependencyAttribute>(),
					kept => kept.Type == constructor.DeclaringType && kept.MemberTypes.HasFlag(AllProperties)
				)
		);
	}
}
