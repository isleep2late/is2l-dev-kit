# Third-party notices

IS2L Dev Kit's own source is under the MIT licence (see `LICENSE`). A published desktop build also carries the
packages in the first table; an Android build carries the set under "Android build".

## Desktop build

The list is the package set of the linux-x64 publish (`src/Desktop/obj/project.assets.json`); the
licence column is the licence expression each package states in its own `.nuspec`.

| Package | Version | Licence stated by the package |
|---|---|---|
| Avalonia | 12.1.6 | MIT |
| Avalonia.Desktop | 12.1.6 | MIT |
| Avalonia.Themes.Fluent | 12.1.6 | MIT |
| Avalonia.Fonts.Inter | 12.1.6 | MIT (package); the Inter font files inside are under the SIL Open Font License 1.1 |
| Avalonia.Skia | 12.1.6 | MIT |
| Avalonia.HarfBuzz | 12.1.6 | MIT |
| Avalonia.X11 | 12.1.6 | MIT |
| Avalonia.FreeDesktop | 12.1.6 | MIT |
| Avalonia.FreeDesktop.AtSpi | 12.1.6 | MIT |
| Avalonia.Win32 | 12.1.6 | MIT |
| Avalonia.Native | 12.1.6 | MIT |
| Avalonia.Remote.Protocol | 12.1.6 | MIT |
| Avalonia.BuildServices | 11.3.2 | MIT (build time only) |
| Avalonia.Angle.Windows.Natives | 2.1.27548.20260419 | a licence file inside the package (ANGLE, BSD-3-Clause); Windows builds only |
| SkiaSharp | 3.119.4 | MIT |
| SkiaSharp.NativeAssets.Linux / .Win32 / .macOS / .WebAssembly | 3.119.4 | MIT (package); the Skia library inside is BSD-3-Clause |
| HarfBuzzSharp | 8.3.1.3 | MIT |
| HarfBuzzSharp.NativeAssets.Linux / .Win32 / .macOS / .WebAssembly | 8.3.1.3 | MIT (package); the HarfBuzz library inside is under the "Old MIT" licence |
| MicroCom.Runtime | 0.11.6 | MIT |
| Tmds.DBus.Protocol | 0.94.1 | MIT |
| .NET runtime (self-contained builds) | 10.0 | MIT; its own third-party notices ship with the runtime |
| SharpCompress | 0.50.8 | MIT |
| ZstdSharp.Port | 0.8.8 | MIT |

Not checked file by file: the licence texts inside the native libraries (Skia, HarfBuzz, ANGLE) and inside the font
package are named above from the upstream projects' published licences, not from a reading of each binary.

## Android build

An APK built by `./build.sh android` carries the packages below instead of the desktop set. The list is every package
in `src/Android/obj/project.assets.json` after a build (115 packages: `Microsoft.Maui.Controls` 10.0.100 and the 112
it pulls in, listed below, plus `SharpCompress` 0.50.8 and `ZstdSharp.Port` 0.8.8, both MIT); the licence is the
licence expression each package states in its own `.nuspec`.

**MIT** (20 packages): Microsoft.Extensions.Configuration.Abstractions 10.0.0, Microsoft.Extensions.Configuration
10.0.0, Microsoft.Extensions.DependencyInjection.Abstractions 10.0.0, Microsoft.Extensions.DependencyInjection 10.0.0,
Microsoft.Extensions.Diagnostics.Abstractions 10.0.0, Microsoft.Extensions.FileProviders.Abstractions 10.0.0,
Microsoft.Extensions.Hosting.Abstractions 10.0.0, Microsoft.Extensions.Logging.Abstractions 10.0.0,
Microsoft.Extensions.Logging 10.0.0, Microsoft.Extensions.Options 10.0.0, Microsoft.Extensions.Primitives 10.0.0,
Microsoft.Maui.Controls.Build.Tasks 10.0.100, Microsoft.Maui.Controls.Core 10.0.100, Microsoft.Maui.Controls.Xaml
10.0.100, Microsoft.Maui.Controls 10.0.100, Microsoft.Maui.Core 10.0.100, Microsoft.Maui.Essentials 10.0.100,
Microsoft.Maui.Graphics 10.0.100, Microsoft.Maui.Resizetizer 10.0.100, Microsoft.NET.ILLink.Tasks 10.0.10.

**MIT AND Apache-2.0** (89 packages; the .NET binding is MIT, the AndroidX, Google and Kotlin library inside is
Apache-2.0): GoogleGson 2.13.1.1, Xamarin.AndroidX.Activity.Ktx 1.10.1.3, Xamarin.AndroidX.Activity 1.10.1.3,
Xamarin.AndroidX.Annotation.Experimental 1.5.1.1, Xamarin.AndroidX.Annotation.Jvm 1.9.1.5, Xamarin.AndroidX.Annotation
1.9.1.5, Xamarin.AndroidX.AppCompat.AppCompatResources 1.7.1.1, Xamarin.AndroidX.AppCompat 1.7.1.1,
Xamarin.AndroidX.Arch.Core.Common 2.2.0.18, Xamarin.AndroidX.Arch.Core.Runtime 2.2.0.18, Xamarin.AndroidX.Browser
1.8.0.11, Xamarin.AndroidX.CardView 1.0.0.36, Xamarin.AndroidX.Collection.Jvm 1.5.0.3, Xamarin.AndroidX.Collection.Ktx
1.5.0.3, Xamarin.AndroidX.Collection 1.5.0.3, Xamarin.AndroidX.Concurrent.Futures 1.3.0.1,
Xamarin.AndroidX.ConstraintLayout.Core 1.1.1.3, Xamarin.AndroidX.ConstraintLayout 2.2.1.3,
Xamarin.AndroidX.CoordinatorLayout 1.3.0.3, Xamarin.AndroidX.Core.Core.Ktx 1.16.0.3, Xamarin.AndroidX.Core.ViewTree
1.0.0.3, Xamarin.AndroidX.Core 1.16.0.3, Xamarin.AndroidX.CursorAdapter 1.0.0.34,
Xamarin.AndroidX.CustomView.PoolingContainer 1.1.0.1, Xamarin.AndroidX.CustomView 1.2.0.1,
Xamarin.AndroidX.DrawerLayout 1.2.0.18, Xamarin.AndroidX.DynamicAnimation 1.1.0.3, Xamarin.AndroidX.Emoji2.ViewsHelper
1.5.0.6, Xamarin.AndroidX.Emoji2 1.5.0.6, Xamarin.AndroidX.ExifInterface 1.4.1.1, Xamarin.AndroidX.Fragment.Ktx
1.8.8.1, Xamarin.AndroidX.Fragment 1.8.8.1, Xamarin.AndroidX.Interpolator 1.0.0.34,
Xamarin.AndroidX.Lifecycle.Common.Jvm 2.9.2.1, Xamarin.AndroidX.Lifecycle.Common 2.9.2.1,
Xamarin.AndroidX.Lifecycle.LiveData.Core.Ktx 2.9.2.1, Xamarin.AndroidX.Lifecycle.LiveData.Core 2.9.2.1,
Xamarin.AndroidX.Lifecycle.LiveData 2.9.2.1, Xamarin.AndroidX.Lifecycle.Process 2.9.2.1,
Xamarin.AndroidX.Lifecycle.Runtime.Android 2.9.2.1, Xamarin.AndroidX.Lifecycle.Runtime.Ktx.Android 2.9.2.1,
Xamarin.AndroidX.Lifecycle.Runtime.Ktx 2.9.2.1, Xamarin.AndroidX.Lifecycle.Runtime 2.9.2.1,
Xamarin.AndroidX.Lifecycle.ViewModel.Android 2.9.2.1, Xamarin.AndroidX.Lifecycle.ViewModel.Ktx 2.9.2.1,
Xamarin.AndroidX.Lifecycle.ViewModel 2.9.2.1, Xamarin.AndroidX.Lifecycle.ViewModelSavedState.Android 2.9.2.1,
Xamarin.AndroidX.Lifecycle.ViewModelSavedState 2.9.2.1, Xamarin.AndroidX.Loader 1.1.0.34,
Xamarin.AndroidX.Navigation.Common.Android 2.9.2.1, Xamarin.AndroidX.Navigation.Common 2.9.2.1,
Xamarin.AndroidX.Navigation.Fragment 2.9.2.1, Xamarin.AndroidX.Navigation.Runtime.Android 2.9.2.1,
Xamarin.AndroidX.Navigation.Runtime 2.9.2.1, Xamarin.AndroidX.Navigation.UI 2.9.2.1,
Xamarin.AndroidX.ProfileInstaller.ProfileInstaller 1.4.1.5, Xamarin.AndroidX.RecyclerView 1.4.0.3,
Xamarin.AndroidX.ResourceInspection.Annotation 1.0.1.22, Xamarin.AndroidX.SavedState.SavedState.Android 1.3.1.1,
Xamarin.AndroidX.SavedState.SavedState.Ktx 1.3.1.1, Xamarin.AndroidX.SavedState 1.3.1.1,
Xamarin.AndroidX.Security.SecurityCrypto 1.1.0.4-alpha07, Xamarin.AndroidX.SlidingPaneLayout 1.2.0.22,
Xamarin.AndroidX.Startup.StartupRuntime 1.2.0.5, Xamarin.AndroidX.SwipeRefreshLayout 1.1.0.29,
Xamarin.AndroidX.Tracing.Tracing.Android 1.3.0.1, Xamarin.AndroidX.Tracing.Tracing 1.3.0.1,
Xamarin.AndroidX.Transition 1.6.0.1, Xamarin.AndroidX.VectorDrawable.Animated 1.2.0.8, Xamarin.AndroidX.VectorDrawable
1.2.0.8, Xamarin.AndroidX.VersionedParcelable 1.2.1.3, Xamarin.AndroidX.ViewPager 1.1.0.4, Xamarin.AndroidX.ViewPager2
1.1.0.8, Xamarin.AndroidX.Window.WindowCore.Jvm 1.4.0.1, Xamarin.AndroidX.Window.WindowCore 1.4.0.1,
Xamarin.AndroidX.Window 1.4.0.1, Xamarin.Google.Android.Material 1.12.0.5, Xamarin.Google.Code.FindBugs.JSR305
3.0.2.21, Xamarin.Google.Crypto.Tink.Android 1.18.0.1, Xamarin.Google.ErrorProne.Annotations 2.41.0.1,
Xamarin.Google.Guava.ListenableFuture 1.0.0.29, Xamarin.Jetbrains.Annotations 26.0.2.3, Xamarin.JSpecify 1.0.0.4,
Xamarin.Kotlin.StdLib 2.2.0.1, Xamarin.KotlinX.Coroutines.Android 1.10.2.1, Xamarin.KotlinX.Coroutines.Core.Jvm
1.10.2.1, Xamarin.KotlinX.Coroutines.Core 1.10.2.1, Xamarin.KotlinX.Serialization.Core.Jvm 1.9.0.1,
Xamarin.KotlinX.Serialization.Core 1.9.0.1.

**MIT AND BSD-2-Clause AND Apache-2.0** (4 packages; the .NET binding is MIT, the Glide library inside is under
BSD-2-Clause and Apache-2.0 terms): Xamarin.Android.Glide.Annotations 4.16.0.14, Xamarin.Android.Glide.DiskLruCache
4.16.0.14, Xamarin.Android.Glide.GifDecoder 4.16.0.14, Xamarin.Android.Glide 4.16.0.14.

The Apache-2.0 licence text is at <https://www.apache.org/licenses/LICENSE-2.0>. Whoever hands an APK on to others
passes these notices on with it. The .NET for Android runtime inside the APK is MIT. Not checked file by file: the
licence texts and NOTICE files inside these packages were not read; the expressions above are what each package
declares.

## Everything else

The plug-in SDK (`build/Isleep2late.Plugins.Sdk`) and the frame itself use only the .NET base class library:
`System.IO.Compression` for packages, `System.Security.Cryptography` for SHA-256 and ECDSA P-256, `System.Net.Http`
for the plug-in index, `System.Text.Json` for manifests.

`tools/plugins/pack.py` uses the Python standard library and, for signing only, calls the `openssl` program installed
on your machine. Nothing of OpenSSL is redistributed.

The example plug-in references Avalonia at build time and ships none of it: the frame supplies it.

The application icon (`src/Desktop/Assets/icon.png`, `icon.ico`; the Android icon and splash use the same picture) is original, drawn by `tools/icon/make_icon.py`.

## Vendored sources and data

| What | Where | Licence |
|---|---|---|
| Ghidra 12.1.2 decompiler and SLEIGH C++ sources | `native/sleigh/ghidra` | Apache License 2.0, `native/sleigh/ghidra/LICENSE`; see `native/sleigh/NOTICE` |
| Ghidra 12.1.2 compiled processor descriptions (`.sla`, `.pspec`, `.cspec`) | `plugins/samples/sleigh-languages/languages` | Apache License 2.0, `plugins/samples/sleigh-languages/LICENSE`; see its `NOTICE` |

Ghidra is developed by the National Security Agency. A desktop build made with `./build.sh desktop` after
`./build.sh sleigh` carries the compiled library and `LICENSE.ghidra` next to the executable.

The decompiler library links zlib (zlib licence) from the system it is built on; the Windows build links zlib, the
GCC runtime and libstdc++ (GCC Runtime Library Exception) statically. None of their sources are in this repository.
