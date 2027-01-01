# P1 — motion and procedural artwork

J-06, J-08. Independent `.art.json` v1 owns an ordered stack of named procedural
RGBA8 layers with rectangular selections, stamps, transformations and filters.
No timeline is required. A separate version 1 `.sprite.json` file embeds one
such artwork per keyed cel. Repeating a cel key links exposures; unique keys
remain independent even with identical pixels. Exact integer ticks at a declared rate,
forward loop or hold, with explicit pivots and sockets. No implicit retiming or trimming.
Use bounded integer paint operations and the native linear Q24 compositor and PNG encoder.
Precharge all layers and frames before evaluation. Keep logical frame keys distinct
from pixel identities; reject fractional ticks. P1 owns typed requests and publication.

Experimental.18 extends v1 additively. Older strict readers reject the new fields.
Only a sprite cel can place one locally named illustration beneath its paint.
Flatten each referenced definition once to straight RGBA8 per evaluation, translate
by integer pixels and clip. Count the placement as one of 16 layers. No nesting.
For stills, definitions and cels, apply ordered regional adjustments to the completed
RGBA8 composite. Preserve alpha, transparent pixels and samples outside each selection.
Validate unused and hidden inputs. Precharge definitions once, placements and adjustments
per destination canvas. Check the source byte limit before and after edits.
Refuse exceeded byte, pixel and sheet limits with `RESOURCE_LIMIT` before drawing.
Use separate caches for each side of a comparison.

Replace only named, non-overlapping objects. List uses across clips, but measure
changes within the selected timeline. Match by frame key and compare absolute start,
duration, cel, pivot and sockets even when only one frame is selected.

Linux native path rules apply. Replace the source only with a matching revision and
atomic write. Derivatives publish together into a fresh directory, with sheet map and
provided-artifact v1 payload verified before publication. The map including socket data
is a sibling of the closed payload directory.
No native admission, multi-file undo, external scripts or producer runtime dependency.
