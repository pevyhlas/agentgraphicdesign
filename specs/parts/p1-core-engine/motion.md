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

Linux native path rules apply. Replace the source only with a matching revision and
atomic write. Derivatives publish together into a fresh directory, with sheet map and
provided-artifact v1 payload verified before publication. The map including socket data
is a sibling of the closed payload directory.
No native admission, multi-file undo, external scripts or producer runtime dependency.
