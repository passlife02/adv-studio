# Changelog

All notable changes to ADV Studio Native are documented here.

## [0.1.0] - 2026-11-29

### Added

- Native WPF/.NET 8 ADV Studio, runtime player and project compiler.
- Visual plot planner with draggable blocks, connections, grid snap, auto layout and undo/redo.
- Story map with reachability, dead ends, longest path and clickable diagnostics.
- Performance timeline with background, character, effects, audio, dialogue, camera and opacity tracks.
- Live preview from an arbitrary scene, with line numbers, scene jumping and editable debug variables.
- AI-assisted writing, structural review and multimodal image analysis.
- Vision import: classify and import screenshots as backgrounds, sprites or CG, then generate timeline events, plot blocks or a `vision-scene.adv`.
- Asset manager: thumbnails, search/filter, reference locations, missing resources, duplicate detection and audio preview.
- Native project packaging: portable ZIP and single-file Setup EXE.

### Fixed

- Input box vertical centering and editor line-number alignment.
- Runtime easing for show/hide/move and the `dur=` parameter for character moves.
- Generated `@show` avoids invalid `hina hina` asset lookups.
- Vision local classification honors the source asset kind instead of treating every alpha background as a sprite.

[0.1.0]: https://github.com/passlife02/adv-studio/releases/tag/v0.1.0
