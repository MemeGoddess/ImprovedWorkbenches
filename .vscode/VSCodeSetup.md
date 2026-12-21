## Building in Visual Studio Code

Install the .NET SDK and the C# Dev Kit extension, then open the repository folder. Use the `Build mod` task (Ctrl+Shift+B) or run:

```sh
dotnet build Source/ImprovedWorkbenches.slnx
```

The project targets `net10.0` for RimWorld 1.7 and uses the RimWorld reference package; Harmony is expected in the local `lib/` directory. The repository root is the mod folder; compiled output goes to the selected version's `Assemblies/` directory.
