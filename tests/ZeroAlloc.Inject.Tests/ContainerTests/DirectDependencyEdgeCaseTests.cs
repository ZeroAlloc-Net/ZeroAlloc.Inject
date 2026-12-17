using Microsoft.Extensions.DependencyInjection;

namespace ZeroAlloc.Inject.Tests.ContainerTests;

/// <summary>
/// Shapes where a direct dependency call must not change what GetService did: the constructor an
/// overload resolves to, a framework interface a service also implements, and a registration whose
/// type collides with the synthesized IEnumerable of another.
/// </summary>
public class DirectDependencyEdgeCaseTests
{
    private const string Source = """
        using System;
        using System.Collections;
        using System.Collections.Generic;
        using Microsoft.Extensions.DependencyInjection;
        using ZeroAlloc.Inject;
        namespace TestApp;

        public interface IRepo { }
        [Transient]
        public class Repo : IRepo { }

        [Transient]
        public class OverloadConsumer
        {
            public string Used { get; }
            [ActivatorUtilitiesConstructor]
            public OverloadConsumer(IRepo repo) { Used = "interface"; }
            public OverloadConsumer(Repo repo) { Used = "concrete"; }
        }

        [Singleton]
        public class OwnProvider : IServiceProvider
        {
            public object? GetService(Type serviceType) => null;
        }

        [Transient]
        public class ProviderConsumer
        {
            public ProviderConsumer(IServiceProvider provider) { Provider = provider; }
            public IServiceProvider Provider { get; }
        }

        [Transient(AllowMultiple = true)]
        public class Item { }

        [Singleton]
        public class CustomItems : IEnumerable<Item>
        {
            public IEnumerator<Item> GetEnumerator() => throw new NotSupportedException();
            IEnumerator IEnumerable.GetEnumerator() => throw new NotSupportedException();
        }
        """;

    private static readonly GeneratedApp App = GeneratedApp.Compile(Source);

    public static TheoryData<bool> Modes => new() { true, false };

    private static IServiceProvider Build(bool hybrid) => hybrid ? App.BuildHybrid() : App.BuildStandalone();

    [Theory]
    [MemberData(nameof(Modes))]
    public void MarkedConstructor_IsStillTheOneThatRuns(bool hybrid)
    {
        var consumer = Build(hybrid).GetService(App.Type("OverloadConsumer"))!;

        Assert.Equal("interface", consumer.GetType().GetProperty("Used")!.GetValue(consumer));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void FrameworkInterfaceDependency_IsTheProvider_NotAServiceThatImplementsIt(bool hybrid)
    {
        var provider = Build(hybrid);
        var consumer = provider.GetService(App.Type("ProviderConsumer"))!;

        Assert.Same(provider, consumer.GetType().GetProperty("Provider")!.GetValue(consumer));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void ExplicitEnumerableRegistration_WinsOverTheSynthesizedArray(bool hybrid)
    {
        var provider = Build(hybrid);
        var type = typeof(IEnumerable<>).MakeGenericType(App.Type("Item"));

        Assert.IsType(App.Type("CustomItems"), provider.GetService(type));
        using var scope = ((IServiceScopeFactory)provider).CreateScope();
        Assert.IsType(App.Type("CustomItems"), scope.ServiceProvider.GetService(type));
    }
}
