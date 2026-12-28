# Export a rendered still from an independent producer

[Tile.cs](Tile.cs) draws a 32×32 beveled tile with light from the upper left.
It uses only the .NET 10 SDK and standard library. The producer and AGD exchange
files; neither needs a reference to the other's code.

From the repository root, use a fresh local directory:

```sh
work=$(mktemp -d)
dotnet run --file examples/producer-neutral/Tile.cs -- "$work/bundle"
```

The bundle must contain exactly `artifact.json` and `tile.png`. Keep source,
logs and import destinations outside it. Use a trusted directory with no
concurrent writers. The example refuses existing destinations; if interrupted,
discard the incomplete bundle and start with a fresh path.

## Adapt the producer

Replace `RenderTile()` with your renderer's encoded PNG. Use a full, untrimmed
canvas, noninterlaced 8-bit sRGB RGBA with straight alpha, and only the
[allowed PNG chunks](../../docs/contracts/artifact-preflight-v1.md). Update
the canvas dimensions, pivot (measured from the top-left pixel edge), IDs and
optional producer claims. The sample encoder assumes a square under 256 pixels.

Compute `byteLength` and lowercase SHA-256 from the **finished PNG bytes**.
Use that same hash for `files[0].sha256` and `still.fileSha256`. The path is
relative to the descriptor. Follow the [closed v1 descriptor](../../docs/contracts/provided-artifact-v1.md);
keep producer-specific settings outside the bundle.

## Smoke test with AGD

Use an `agd` build with `pixels import` (absent from 0.3.0) on the qualified
.NET 10 Linux x64 profile. Run after the producer exits successfully:

```sh
agd pixels import "$work/tile.pixels" --descriptor "$work/bundle/artifact.json" \
  --name Tile --layer-name Rendered -f json
agd pixels inspect "$work/tile.pixels" -f json
```

Expect one 32×32 layer named `Rendered`. [Still import](../../docs/native-still-import.md)
preserves the original files and editable samples. The pivot stays in the import
record. `admitted` and `provenanceVerified` remain `false`. This example supplies
one still; it carries no tile-set behavior, animation or editable 3D geometry.
