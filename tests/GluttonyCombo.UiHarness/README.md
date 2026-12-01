# GluttonyCombo real-source UI harness

Renders the real GluttonyCombo shell (`GluttonyShellView`, `GluttonyChrome`), preset card box (`InfoBox`), text and notice widgets and the "New changes" window to PNG on the CPU. Run it with `dotnet run --project GluttonyCombo.UiHarness.csproj -c Release`.

**Build prerequisite:** `DalamudLibPath` must point at a Dalamud payload folder (Dalamud.dll, Dalamud.Bindings.ImGui.dll, cimgui.dll), e.g.
`set DalamudLibPath=%APPDATA%\XIVLauncher\addon\Hooks\dev`. Without it the project does not resolve `Dalamud` / `Dalamud.Bindings.ImGui` and the build
prints a long cascade of CS0246/CS0103 errors (`ImGuiWindowFlags`, `ImDrawListPtr`, ...) that looks like a stub gap but is not one; the csproj now
stops with one clear message instead.
