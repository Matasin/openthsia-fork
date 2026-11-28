# Local Build Rules

## macOS app

- Always build the macOS app with `./build-macos.sh --install`, never the bare build command.
- This replaces `/Applications/Openthesia.app` and refreshes Launch Services, so Spotlight opens the newest build.
