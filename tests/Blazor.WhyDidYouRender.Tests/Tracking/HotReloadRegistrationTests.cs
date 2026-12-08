using System.Collections;
using System.Reflection;
using System.Reflection.Metadata;
using System.Runtime.CompilerServices;
using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// Hot Reload finds the library's handler by reflection, so the library still compiles when the attribute goes or the
/// method's name or parameter changes. This finds and calls it the way Hot Reload does.
/// </summary>
[Collection(SharedGlobalStateCollection.Name)]
public class HotReloadRegistrationTests
{
	[Fact]
	public void Hot_reload_finds_the_registered_handler_and_clears_the_catalogs()
	{
		var before = TrackedFieldCatalog.For(typeof(ReloadedComponent));
		Assert.Same(before, TrackedFieldCatalog.For(typeof(ReloadedComponent)));

		HotReload(typeof(ReloadedComponent));

		Assert.NotSame(before, TrackedFieldCatalog.For(typeof(ReloadedComponent)));
	}

	[Fact]
	public void A_type_that_gains_a_settable_member_is_no_longer_immutable()
	{
		var type = new EditedType();
		Assert.True(ValueComparer.IsImmutable(type));

		type.HasSettableMember = true;
		HotReload(type);

		Assert.False(ValueComparer.IsImmutable(type));
	}

	/// <summary>
	/// Covers each <c>ConditionalWeakTable&lt;Type, ...&gt;</c> that's in a static field, or in an object of a nested class
	/// that its outer class keeps in one. A new one of those fails this until Hot Reload clears it too; any other kind of
	/// cache goes unnoticed. The one each <see cref="ComponentFilter"/> has isn't covered or cleared, and needn't be: its
	/// answers depend only on the type's name and namespace.
	/// </summary>
	[Fact]
	public void Hot_reload_clears_every_static_cache_of_what_a_type_is_like()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Shown<Probe>>(Pass);
		cut.Render(Pass);
		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<Shown<Probe>>().Verdict);
		Assert.True(TrackedFieldCatalog.TryMarkFailureReported(typeof(Shown<Probe>), TrackingFailure.State));
		var caches = TypesInStaticCaches();
		Assert.Equal(9, caches.Count);
		Assert.All(caches, cache => Assert.True(KnowsTheProbe(cache.Value), $"{cache.Key} never saw the probe: use it above."));

		HotReload(typeof(Probe));

		Assert.DoesNotContain(TypesInStaticCaches(), cache => KnowsTheProbe(cache.Value));

		static void Pass(ComponentParameterCollectionBuilder<Shown<Probe>> parameters) =>
			parameters
				.Add(c => c.Value, new Probe(1))
				.Add(c => c.Values, [new Probe(1)])
				.Add(c => c.OnPick, EventCallback.Factory.Create<Probe>(typeof(Probe), Pick));

		static void Pick(Probe probe) { }

		static bool KnowsTheProbe(List<Type> types) =>
			types.Exists(type => type.ToString().Contains(nameof(Probe), StringComparison.Ordinal));
	}

	/// <summary>Every cache keyed by type that a static field of the library holds, directly or in a class made to hold them.</summary>
	private static Dictionary<string, List<Type>> TypesInStaticCaches()
	{
		const BindingFlags declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
		var statics = typeof(TrackedFieldCatalog)
			.Assembly.GetTypes()
			.Where(type => !type.ContainsGenericParameters)
			.SelectMany(type => type.GetFields(declared | BindingFlags.Static))
			.ToList();
		var direct = statics.Where(IsCacheByType).Select(field => (Field: field, Owner: (object?)null));
		var held = statics
			.Where(field => field.FieldType.DeclaringType == field.DeclaringType && field.FieldType.IsClass)
			.SelectMany(holder =>
				holder
					.FieldType.GetFields(declared | BindingFlags.Instance)
					.Where(IsCacheByType)
					.Select(field => (Field: field, Owner: holder.GetValue(null)))
			);
		return direct
			.Concat(held)
			.ToDictionary(
				cache => $"{cache.Field.DeclaringType}.{cache.Field.Name}",
				cache => ((IEnumerable)cache.Field.GetValue(cache.Owner)!).Cast<object>().Select(KeyOf).ToList()
			);
	}

	private static bool IsCacheByType(FieldInfo field) =>
		field.FieldType is { IsGenericType: true } type
		&& type.GetGenericTypeDefinition() == typeof(ConditionalWeakTable<,>)
		&& type.GetGenericArguments()[0] == typeof(Type);

	private static Type KeyOf(object entry) => (Type)entry.GetType().GetProperty("Key")!.GetValue(entry)!;

	private static void HotReload(Type updatedType)
	{
		var clearCacheMethods = typeof(TrackedFieldCatalog)
			.Assembly.GetCustomAttributes<MetadataUpdateHandlerAttribute>()
			.Select(handler => FindClearCache(handler.HandlerType))
			.OfType<MethodInfo>()
			.ToList();
		Assert.NotEmpty(clearCacheMethods);
		foreach (var clearCache in clearCacheMethods)
			clearCache.Invoke(null, [new[] { updatedType }]);
	}

	private static MethodInfo? FindClearCache(Type handlerType) =>
		handlerType.GetMethod("ClearCache", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, [typeof(Type[])]);

	private sealed class ReloadedComponent : ComponentBase;

	private sealed record Probe(int Id);

	private sealed class Shown<T> : TrackedComponentBase
	{
		[Parameter]
		public T? Value { get; set; }

		[Parameter, TrackState(TrackCollectionContents = true)]
		public List<T>? Values { get; set; }

		[Parameter]
		public EventCallback<T> OnPick { get; set; }
	}

	/// <summary>A type whose code changes while the app runs, which a test can't do to a real one.</summary>
	private sealed class EditedType() : TypeDelegator(typeof(Probe))
	{
		public bool HasSettableMember { get; set; }

		public override FieldInfo[] GetFields(BindingFlags bindingAttr) =>
			HasSettableMember ? [.. base.GetFields(bindingAttr), .. typeof(StrongBox<int>).GetFields()] : base.GetFields(bindingAttr);
	}
}
