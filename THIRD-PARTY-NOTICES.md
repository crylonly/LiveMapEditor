# Third-party notices

| Bundled resource | License and notice | Upstream |
| --- | --- | --- |
| Lönn Lua definitions and language data under `LiveMapEditor/LoennCore/` | [MIT](LiveMapEditor/LoennCore/LICENSE) | [Lönn](https://github.com/CelestialCartographers/Loenn) |
| Lucide 0.468.0 raster icon atlas, including Feather-derived icons | [ISC](LICENSES/Lucide-LICENSE.txt), [Feather MIT](LICENSES/Feather-MIT.txt) | [Lucide 0.468.0](https://github.com/lucide-icons/lucide/tree/0.468.0), [Feather](https://github.com/feathericons/feather) |
| Inter glyph atlas | [SIL OFL 1.1](LICENSES/Inter-OFL.txt) | [Inter via Google Fonts](https://github.com/google/fonts/tree/main/ofl/inter) |
| Source Han Sans SC glyph atlas | [SIL OFL 1.1](LICENSES/SourceHanSansSC-OFL.txt) | [Adobe Source Han Sans](https://github.com/adobe-fonts/source-han-sans) |
| Noto Sans KR glyph atlas | [SIL OFL 1.1](LICENSES/NotoSansKR-OFL.txt) | [Noto Sans KR via Google Fonts](https://github.com/google/fonts/tree/main/ofl/notosanskr) |

The font resources are raster glyph pages and metrics. Inter, Source Han Sans SC, and Noto Sans KR are the font inputs for the four embedded weights. The source workspace also contains a legacy Noto Sans SC atlas and its notice from the earlier single-weight generator.

Keep the project MIT license as `LICENSE.txt`, the Lönn MIT notice as `LOENN-LICENSE.txt`, and the icon and font license files under `Licenses/` in redistributions of the mod ZIP.

## Build and runtime dependencies

The project targets .NET 8. Its project file resolves Celeste, FNA, MMHOOK_Celeste, KeraLua, Mono.Cecil, MonoMod.RuntimeDetour, and MonoMod.Utils from a local [Everest](https://everestapi.github.io/)-enabled Celeste installation. The existing ZIP ships the editor assembly and its resources. Lönn is a separate editor. AuspiciousHelper is optional for Channels, and individual maps may require their own third-party helpers or assets.

For a local source build, set `CELESTE_DIR` to your Everest-enabled Celeste installation in your shell and run `dotnet build LiveMapEditor/LiveMapEditor.csproj -c Release` from the repository root.
