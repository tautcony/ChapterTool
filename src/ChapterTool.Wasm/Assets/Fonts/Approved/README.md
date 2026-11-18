# Browser font sources

This directory contains the approved browser font files and their license notices. Keep the font bytes unchanged.

The browser publish workflow runs `scripts/ci/prepare-browser-fonts.mjs`. It writes content-addressed files and a release-bound manifest into the published `wwwroot/fonts` directory.

The first external-font release has no earlier font manifest to retain. For later font releases, set `CHAPTERTOOL_RETAINED_FONT_WWWROOT` to the preceding published site's `wwwroot` directory. The preparation script validates and copies its manifests, fonts, and license notices into the new artifact.
