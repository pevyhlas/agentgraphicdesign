# Film review and production

Keep v1 `.film.json` separate from sprite and vector documents. Bind ordered,
uniquely keyed shots at an integral rate dividing 48,000. Each declares length
independently of its PNG pins. A still is an explicit hold. Sequences map
zero-based frame numbers to relative paths and lowercase SHA-256. Supply
straight RGBA8 PNGs for shots and artwork, including opaque images. Missing
slots are incomplete: review can publish diagnostics, but a production
range with any hole cannot publish. Never skip, substitute or implicitly
hold a frame. Changed pins, unsafe paths and malformed content refuse
publication. Compare consecutive decoded samples within each sequence.
Flag duplicates, freezes and large changes separately from intentional cuts.
Report exact frame/time and selected moments in an offline storyboard and sheet.

Compile ranges on an integer clock. Adjacent clips cut or fade through
black. Independently pan and zoom the shot between two contained source
rectangles over its full duration. Composite pinned title and caption
artwork above it in declared order with checked safe rectangles, linear
position and opacity endpoints. Use the presentation renderer and document
sampling and alpha behavior. Place canonical mono 48 kHz PCM16 WAV cues
at exact frames; reject overlap, overrun and silent truncation. Publish a
deterministic Motion JPEG AVI with explicit lossy warning and optional PCM,
or numbered lossless PNGs and synchronized WAV for an independent editor.
Record input revision, range and output hashes. No external executable
dependency. A requested range renders the same frames and samples as
slicing the complete output.

Reuse the asset file gate and caller confinement for every source and
destination. Return compact counts and bounded diagnostics. CLI and MCP
share the operation. Capture, rights, acceptance and external encoding
remain project responsibilities.
