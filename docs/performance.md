---
id: performance
title: Performance
slug: /docs/performance
description: Startup time and resolution benchmarks for ZeroAlloc.Inject vs MS DI and Jab.
sidebar_position: 8
---

# Performance

## Methodology

The resolution, scope and scaling tables were re-measured on a dedicated laptop:

- **Machine** dedicated laptop, Intel Core i9-12900HK, 20 logical and 14 physical cores, Windows 11 10.0.26300, on AC power in the high performance plan, not pinned to cores
- **Runtime** .NET SDK 11.0.101 running .NET 10.0.16, BenchmarkDotNet 0.15.8, three launches
- **Source** `benchmarks/ZeroAlloc.Inject.Benchmarks/`, commands `--filter '*ResolutionBenchmarks*'` and `--filter '*ScalingBenchmarks*'`, both with `--launchCount 3`

The registration table further down is from the earlier run of 2026-10-17 (.NET 10.0.13, SDK 10.0.402, pinned to two performance cores with `--affinity 20`) and has not been re-measured. There was no run of `main` for comparison, so the tables show the code as it is, not a before and after.

> Allocations are exact. Speed is shown as same-run ratios; absolute timings are not published.

Every benchmark ran out of process in three launches. Each table gives each container's time relative
to MS DI in the same scenario and the same run, as the mean of the three per-launch ratios with the
lowest and highest in brackets. A ratio below 1 is faster than MS DI.

Four containers participate in every scenario where applicable:

- **MS DI** (`Microsoft.Extensions.DependencyInjection`) — reflection-based runtime registration, the .NET default
- **ZA.Inject Container** — hybrid mode, ZA-generated provider wrapping `IServiceCollection` for framework-service fallback
- **ZA.Inject Standalone** — pure generated provider, no `IServiceCollection`, smallest startup footprint
- **Jab** — the other source-gen DI library; included as the direct rival for the "compile-time DI" positioning

**Apples-to-apples**: every container resolves through the same `IServiceProvider.GetService(...)` extension method path (MS DI's `GetRequiredService<T>()`) — Jab's typed accessor `GetService<T>()` resolves via the same surface. The benchmark Services.cs file defines exactly one service graph; each container registers the same set.

**Where competitors are absent** is documented in the table: Jab is constructor-only (no property injection) and does not support open-generic registration in 0.10.x, so those rows are MS DI + ZA only.

**What each benchmark measures:**

- _Registration benchmarks_ measure the one-time cost of producing a ready-to-use provider — `BuildServiceProvider()`, `BuildZeroAllocInjectServiceProvider()`, `new MyAppStandaloneServiceProvider()`, or `new JabContainer()`.
- _Resolution benchmarks_ measure the steady-state per-call cost of resolving a single service from an already-built provider.

---

## Registration / Startup Benchmarks

<!-- BENCH:START -->
_Last refreshed: 2026-10-17_

| Method | Ratio | Allocated |
|---|---:|---:|
| MS DI — `BuildServiceProvider()` | 1.00 | 4,384 B |
| ZA.Inject Container — `BuildZeroAllocInjectServiceProvider()` | **0.67** (0.63–0.74) | **2,720 B** |
| ZA.Inject Standalone — `new …StandaloneServiceProvider()` | **0.01** (0.01–0.01) | 112 B |
| Jab — `new JabContainer()` | <0.01 | **40 B** |

`BuildZeroAllocInjectServiceProvider()` snapshots the `IServiceCollection` and **lazy-builds the MS DI fallback `IServiceProvider` on first need** via `Interlocked.CompareExchange`. Applications whose registrations are fully ZA-owned (the common case for `[Singleton]`/`[Transient]`/`[Scoped]`-attributed services) never pay the `BuildServiceProvider()` cost at all. The standalone provider and Jab are plain constructor calls, two orders of magnitude cheaper still.

## Resolution Benchmarks

> Time ratios were re-measured on the dedicated laptop described under Methodology. The allocation
> figures are exact and pinned by `ResolutionAllocationTests` and `DependencyResolutionAllocationTests`.
> Baselines under about 1 ns are below the timer resolution, so no ratio is published against the
> hand-written singleton field read.

| Scenario | MS DI | ZA Container | ZA Standalone | Jab | Allocated |
|---|---:|---:|---:|---:|---:|
| Transient (no deps) | 1.00 | 0.96 (0.94–1.01) | 1.00 (0.94–1.03) | **0.38** (0.36–0.39) | 24 B |
| Transient (1 dep) | 1.00 | 1.04 (1.02–1.05) | 1.00 (0.99–1.01) | **0.59** (0.58–0.59) | 48 B |
| Transient (1 property dep) | 1.00 | **0.48** (0.45–0.50) | **0.50** (0.46–0.52) | N/A¹ | 48 B |
| Transient (2 deps) | 1.00 | 1.03 (1.00–1.05) | 1.03 (0.99–1.04) | **0.72** (0.71–0.75) | 104 B |
| Singleton | 1.00 | 1.09 (0.77–1.26) | 1.06 (0.72–1.25) | **0.21** (0.15–0.25) | 0 B |
| Singleton resolved from a scope | 1.00 | 1.33 (1.28–1.41) | 1.32 (1.23–1.43) | N/A | 0 B |
| Decorated transient | 1.00 | 0.74 (0.60–0.92) | 0.65 (0.50–0.75) | **0.24**² (0.18–0.29) | 48 B |
| `IEnumerable<T>` (3 impls) | 1.00 | 1.07 (1.01–1.11) | 1.04 (1.00–1.07) | **0.68** (0.66–0.69) | 168 B |
| Open generic (closed type) | 1.00 | 1.14 (1.12–1.16) | 1.03 (1.02–1.05) | N/A³ | 24 B |
| Create scope | 1.00 / 128 B | 0.63 (0.62–0.63) / 64 B | 0.41 (0.41–0.41) / 64 B | **0.16** (0.15–0.16) / **40 B** | — |
| Resolve scoped, first in a new scope⁴ | 1.00 / 304 B | 0.83 (0.67–1.08) / 120 B | 0.83 (0.66–1.08) / 120 B | **0.61** (0.53–0.69) / 120 B | — |
| Resolve scoped, cached⁵ | 1.00 | 0.27 (0.22–0.30) | 0.26 (0.22–0.28) | **0.04** (0.04–0.05) | 0 B |

_¹ Jab is constructor-only — no property injection._
_² Jab decorator wired via factory (no first-class decorator attribute)._
_³ Jab 0.10.x requires closed types at the `[ServiceProvider]` attribute level._
_⁴ Noisy: the timer steps in 100 ns and a launch takes one invocation per iteration, so the ranges are wide and the ZA and MS DI ranges overlap. One resolve per fresh scope: BenchmarkDotNet runs one invocation per iteration, so this is the first, creating resolve, and the scope itself is created outside the measurement. The 120 B is the benchmark's `ScopedService`, a 24 B object plus its 96 B Guid string; ZA and Jab add nothing to it, MS DI adds 184 B._
_⁵ A service already resolved in a scope created in `[GlobalSetup]`._

On .NET 10, **Jab is the fastest container in every scenario it supports**. ZA.Inject's clear wins over MS DI are property injection (about 2× faster), cached scoped resolves (about 3.7× faster) and scope creation (1.6× to 2.4× faster, at half the allocation). For decorators the ZA modes are 1.4× to 1.5× faster, with wide launch spread. Transients without dependencies or with one or two, singletons, `IEnumerable<T>` and the open generic are within about 15% of MS DI, and a singleton resolved from a scope is about 1.3× slower than MS DI. Allocations never exceed MS DI's.

The **ZA.Inject Container** creates the MS DI fallback scope only on first fallback resolution, via `Interlocked.CompareExchange`. For applications whose registrations are fully ZA-owned (the common case), the fallback scope is never created at all, and creating a scope does not build the MS DI fallback provider either: it is built only if something asks for a service no registration provides. **`IEnumerable<T>` resolutions are also cached** when every entry is `Singleton`: `EnumerableCacheTests` checks that the same array comes back, and `ResolutionAllocationTests` asserts 0 B for repeat resolutions in both modes; the benchmark row above shows the all-`Transient` registration path, which remains genuinely allocation-bound — the cache fires for the singleton-multi-impl scenario.

<!-- BENCH:END -->

### Transients with dependencies

Without dependencies, with one dependency and with two, both ZA modes resolve a transient within about 5% of MS DI's time, and Jab in 0.38× to 0.72×. A dependency the generator owns is a direct call to the dependency's factory, singleton accessor or scoped accessor, and only a dependency it does not own (the hybrid's fallback, a decorated service, `IEnumerable<T>`) goes through `GetService`. Against the hand-written `new ServiceWithMultipleDeps(new SimpleService(), ...)` baseline, which allocates the same 104 B, the two-dependency resolve costs 1.39× in ZA Container (1.29–1.45), 1.38× in ZA Standalone (1.34–1.44), 1.35× in MS DI (1.29–1.38) and 0.97× in Jab (0.91–1.03). The hand-written call is about 10 to 11 ns; the 104 B is the three objects themselves.

### Property injection (about 2× faster than MS DI, Jab N/A)

ZA's `[Inject]` property injection takes **0.48× (Container) and 0.50× (Standalone) of MS DI's time**, about a 2× speedup. MS DI must evaluate a registered factory delegate through its service-descriptor dispatch layer on every call. ZA's generated code reaches the same `new T()` plus property assignment directly.

Jab does not support property injection; users must restructure as constructor injection.

**Property injection vs constructor injection (same 1 dep),** each as a ratio of MS DI's constructor-injection time in the same run, from the run's mean times:

| Mode | Constructor | Property |
|---|---:|---:|
| MS DI | 1.00 | 2.08 |
| ZA Container | 1.08 | 1.00 |
| ZA Standalone | 1.00 | 1.03 |
| Jab | 0.58 | N/A |

MS DI's property injection costs about twice its constructor injection; in both ZA modes the two cost about the same.

### Decorated transients (about 1.4× to 1.5× faster than MS DI)

Decorated services resolve in **0.74× (Container) and 0.65× (Standalone) of MS DI's time**. The spread is wide, because the MS DI launches differ by more than 1.5× (18 to 28 ns). ZA's `[Decorator]` attribute emits a direct `new OuterDecorator(new InnerService())` call with no dictionary access. Jab needs a factory binding and is faster still, at 0.24×.

### `IEnumerable<T>` resolution

The ZA modes resolve within 7% of MS DI (1.04–1.07×), and Jab in 0.68×. Every container materialises a fresh array per call, so all four allocate the same 168 B.

### Scope creation

| Mode | Ratio | Allocated |
|---|---:|---:|
| Jab | **0.16** (0.15–0.16) | **40 B** |
| ZA Standalone | 0.41 (0.41–0.41) | 64 B |
| ZA Container | 0.63 (0.62–0.63) | 64 B |
| MS DI | 1.00 | 128 B |

A scope no longer allocates a lock object, because the list of tracked disposables is its own lock. The 64 B is the benchmark's one-scoped-service graph, pinned by `DependencyResolutionAllocationTests`. Jab is 2.5× to 4× faster than the ZA modes here. The ZA hybrid container creates the MS DI fallback scope only when a resolve needs it, so its scope allocates as little as the standalone one.

### Resolve scoped — first resolve in a new scope

| Mode | Ratio | Allocated |
|---|---:|---:|
| Jab | **0.61** (0.53–0.69) | 120 B |
| ZA Container | 0.83 (0.67–1.08) | 120 B |
| ZA Standalone | 0.83 (0.66–1.08) | 120 B |
| MS DI | 1.00 | 304 B |

This row is noisy: the timer steps in 100 ns and each launch measures one invocation per iteration, so the ZA range reaches above 1. Read it as ZA allocating 184 B less than MS DI and being no slower. The 120 B is not container overhead: it is the benchmark's `ScopedService`, a 24 B object plus its 96 B Guid string, which every container creates on the first resolve in a scope. ZA modes and Jab add **nothing** to it; MS DI adds 184 B. Creating the scope is measured separately under scope creation above.

### Resolve scoped — cached

Once a scope has resolved a service, every later resolve in that scope returns the cached instance. All four containers do that at **0 B**; ZA.Inject asserts it in `ResolutionAllocationTests`, for both the hybrid and the standalone container, alongside steady-state singleton resolution.

### Singleton resolved from a scope

A scope calls the root's singleton accessor directly, at 0 B, pinned by `DependencyResolutionAllocationTests`. In the `SingletonFromScope` benchmark ZA Container takes 1.33× (1.28–1.41) and ZA Standalone 1.32× (1.23–1.43) of MS DI's time. A singleton resolved from a scope is therefore slower than MS DI's, by about 1.5 ns. There was no run of the earlier code, so this shows the current cost, not a change.

### Resolution cost against the number of registrations

`ScalingBenchmarks` resolves the first registration, the last one and an unregistered type with 50, 200 and 500 registrations. Each size is a separate generated library. Ratios are against MS DI in the same run, as the mean of three launches with the lowest and highest in brackets.

| Registrations | Lookup | ZA Container | ZA Standalone | Allocated |
|---:|---|---:|---:|---:|
| 50 | first | 0.89 (0.76–0.99) | 0.82 (0.70–0.94) | 24 B |
| 50 | last | 1.28 (1.25–1.31) | 1.09 (1.08–1.11) | 0 B |
| 50 | unregistered | 2.39 (2.38–2.42) | 1.10 (1.04–1.18) | 0 B |
| 200 | first | 5.51 (5.48–5.53) | 5.26 (5.23–5.28) | 24 B |
| 200 | last | 8.17 (7.97–8.36) | 7.62 (7.28–8.00) | 0 B |
| 200 | unregistered | 11.07 (11.03–11.13) | 8.92 (8.79–9.00) | 0 B |
| 500 | first | 42.9 (39.2–45.2) | 42.9 (39.3–44.9) | 24 B |
| 500 | last | 73.6 (70.4–75.6) | 73.4 (70.5–75.2) | 0 B |
| 500 | unregistered | 105.6 (104.6–106.7) | 103.9 (103.1–105.2) | 0 B |

Resolution cost in ZA grows with the number of registrations, and it does not depend on which registration is asked for: at 500 registrations the first, the last and an unregistered type all take about 250 ns, against about 30 ns at 200 and about 5 ns at 50. MS DI stays at 2 to 6 ns. The generated table is a `FrozenDictionary<Type, int>` and a lookup in a table of that kind is flat. In an isolated check on the same machine, `TryGetValue` on tables of 50 to 2,000 types cost about 4.5 ns at every size. The growing cost is therefore in the generated resolve method, not in the dictionary, and its cause is not yet established. The design intent, one hash lookup regardless of registrations, is not what these numbers show at 200 or 500 registrations.

### Singleton resolution

All four containers allocate 0 B. The ZA modes take 1.06–1.09× MS DI's time, within the launch spread of it (0.72–1.26), and Jab takes 0.21×. The hand-written field read is about 0.7 ns, below the timer's resolution, so no ratio is published against it.

---

## Native AOT

All ZA modes are fully AOT-compatible — no reflection, no `MakeGenericType`, no `Activator.CreateInstance`. Jab is also AOT-compatible. MS DI works under AOT in .NET 8+ but requires `DynamicallyAccessedMembers` annotations on every constructor.

See [Native AOT](native-aot.md) for the `<PublishAot>true</PublishAot>` setup.

---

## Running the Benchmarks Yourself

```bash
# All benchmarks, as measured above
dotnet run -c Release --project benchmarks/ZeroAlloc.Inject.Benchmarks -f net10.0 -- --filter "*" --launchCount 3

# Only resolution
dotnet run -c Release --project benchmarks/ZeroAlloc.Inject.Benchmarks -- --filter "*Resolution*"

# Only registration
dotnet run -c Release --project benchmarks/ZeroAlloc.Inject.Benchmarks -- --filter "*Registration*"

# Resolution cost against 50, 200 and 500 registrations
dotnet run -c Release --project benchmarks/ZeroAlloc.Inject.Benchmarks -- --filter "*ScalingBenchmarks*" --launchCount 3
```

The scaling benchmark's service libraries are generated: `python3 benchmarks/ScaleServices/generate-services.py`.

> Release configuration is required. Debug builds disable inlining and inflate all numbers.

---

## When to Use Which Mode

| Scenario | Recommended | Reason |
|---|---|---|
| Startup time critical (serverless, CLI) | ZA Standalone or Jab | Building the provider takes about 1% of MS DI `BuildServiceProvider()` |
| Decorators, property injection, open generics | ZA (either mode) | Features Jab lacks; decorators about 1.4–1.5× and property injection about 2× faster than MS DI |
| ASP.NET Core with framework services | ZA Container (hybrid) | Required for framework service resolution |
| Pure scope lifecycle throughput | Jab or ZA Standalone | Jab creates scopes about 6× faster than MS DI and ZA Standalone about 2.4× faster; the first scoped resolve is noisy, with Jab at 0.61× and the ZA modes at 0.83× of MS DI |
| AOT publishing | ZA Standalone or Jab | Zero reflection |
| Gradual migration / third-party DI compatibility | MS DI extension method | No behaviour change, compile-time registration only |
