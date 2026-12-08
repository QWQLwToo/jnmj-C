# Background media validation fixtures

These test inputs were retained before cleaning historical `artifacts/` output. Keep them with the smoke source so deleting build output cannot break validation. They are not client payloads.

- `media-integration.html` and `media-reproduction.html`: synthetic media lifecycle scenes.
- `engine-laya.core.min.js` and `engine-laya.ui.min.js`: game-provided Laya runtime originally extracted from `https://web.sanguosha.com/10/pc/libs/min/laya.sgs`.
- `engine-game-images.js` and `engine-scene.js`: game-provided image/scene definitions retained for historical reproduction. Rights remain with their original authors.

Run the built smoke executable from the repository root with `. --component-lifecycle` or `. --background-media`. The latter defaults to `media-integration.html`; `--fixture=` selects an alternate scene. The lobby check (`. --lobby-background --webgl1`) downloads the current game-provided engine separately.

Tests use disposable profiles and synthetic scenes and do not log in to real accounts.
