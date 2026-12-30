# Contributing

Start with a short description of the problem and who it affects. A small reproducible case helps us fix more than a screenshot alone. Use made up names and numbers. Please read [the security notes](SECURITY.md) before sending sensitive information.

1. Fork the repository and create a branch for one change.
2. Build with `.\build.ps1 -Test` on Windows x64 or `bash macOS/build.sh --test` on Apple silicon. Include a regression test where practical. See [release checks](docs/release.md).
3. For interface work, check System, Light and Dark, compact and full windows, keyboard navigation, missing data, privacy mode and paused readings. For chart changes, run `.\benchmark.ps1` and compare sample boundaries as well as frame times.
4. Explain what you changed, what you verified and which systems you could not check. Keep generated files out of the commit. Submit the change under the [MIT license](LICENSE).

Contributions for AMD and Intel hardware, more than 64 logical processors, screen readers, touch screens and small displays are especially useful. Report only configurations you actually tested.
