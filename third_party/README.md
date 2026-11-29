# Third-party register

This directory contains ONLY license records, manifests and review notes. No third-party asset binaries are bundled in this deliverable. For licensed/paid assets, store source artifacts only in permitted private locations and import into Unity according to license; do not commit restricted sources to a public repository.

Add each dependency to `manifest.csv`, verify original provider license and attribution/redistribution conditions; the value `verify` means **not legally approved yet**.

## P9 redistribution review (still pending)

The current manifest records Unity packages, editor/CLI tools and GitHub Actions. `selected`, `optional` and `verify` are not redistribution approval. Before any public distribution, review the actual committed package lock, editor-built player contents (including transitive and native libraries), game assets/fonts/audio/shaders and generated notices against the original license text and exact resolved versions. Distinguish build-only tools from dependencies shipped in the player. Record the license source/date, applicable attribution or notice, commercial-use and redistribution permissions, reviewer and decision per shipped dependency; include required notices in the package. Escalate unknown or incompatible items; do not mark as approved or redistribute until resolved. The inventory in an internal QA ZIP is not a license grant. No license review or legal approval was performed in this pass.
