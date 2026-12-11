# Binary regression checks

Run on Windows with the .NET 10 SDK:

```powershell
dotnet run --project tests/StrikeMultiPadEditor.RegressionTests/StrikeMultiPadEditor.RegressionTests.csproj --configuration Release
```

The harness references the editor project directly and uses temporary synthetic binary fixtures. It does not edit the repository's supplied backup resources.

The current checks cover parameter slot decoding and metadata retention, validated parameter value offsets, KITI/layer record interpretation, BKF kit extraction including exact trailing-byte retention, and rejection of an invalid backup signature.

These are structural regression checks, not a complete compatibility certification for all Strike MultiPad backup versions.
