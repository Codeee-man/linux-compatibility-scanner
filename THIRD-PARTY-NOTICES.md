# Third-party notices

Linux Compat Checker is licensed under the [MIT License](LICENSE). The release builds include the following
third-party components.

## VT323 font

- File: `src/LinuxCompatChecker.App/Assets/Fonts/VT323-Regular.ttf` (embedded in the application binary, unmodified)
- Copyright 2011, The VT323 Project Authors (Peter Hull)
- License: SIL Open Font License, Version 1.1 — full text in
  [`src/LinuxCompatChecker.App/Assets/Fonts/OFL.txt`](src/LinuxCompatChecker.App/Assets/Fonts/OFL.txt)
- Source: https://github.com/google/fonts/tree/main/ofl/vt323

Per the OFL, the font may be bundled with software but may not be sold by itself.

## .NET runtime and WPF

- The Setup and Portable executables are self-contained: they include the .NET 8 runtime, the base class libraries and
  Windows Presentation Foundation (WPF).
- Copyright (c) .NET Foundation and Contributors
- License: MIT — https://github.com/dotnet/runtime/blob/main/LICENSE.TXT and
  https://github.com/dotnet/wpf/blob/main/LICENSE.TXT
- Third-party components of the runtime: https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT

## Inno Setup

- The Setup `.exe` contains the Inno Setup installer engine and uninstaller (the Portable `.exe` does not).
- Copyright (C) Jordan Russell; portions Copyright (C) Martijn Laan
- License: Inno Setup License — https://jrsoftware.org/files/is/license.txt

## Build- and test-only tools (not distributed)

xUnit, Microsoft.NET.Test.Sdk, JsonSchema.Net and check-jsonschema are used only to build and test the project; none
of them are shipped inside the executables.
