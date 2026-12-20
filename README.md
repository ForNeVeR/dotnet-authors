<!--
SPDX-FileCopyrightText: 2025-2026 Friedrich von Never <friedrich@fornever.me>

SPDX-License-Identifier: MIT
-->

dotnet-authors [![Status Zero][status-zero]][andivionian-status-classifier] [![NuGet package][nuget.badge]][nuget.page]
==============
Supporting an open-source project means fulfilling some tasks that are not always pleasant.

One of the less pleasant tasks is maintaining accurate copyright statements and contributor lists across project files.
As projects grow, manually updating copyright years and tracking all contributors becomes time-consuming and
error-prone. This tool aims to automate these maintenance tasks by helping project maintainers keep copyright statements
up-to-date and maintain accurate lists of project contributors.

It will allow to perform hassle-free, asynchronous updates of all the related metadata, and send pull-requests when something requires changes.

Installation
------------
Install as a dotnet tool: either
```console
$ dotnet tool install --global FVNever.DotNetAuthors
```
for global installation or
```console
$ dotnet new tool-manifest
$ dotnet tool install FVNever.DotNetAuthors
```
for local solution-wide installation.

Usage
-----
After installation, the tool will be available in shell as `dotnet authors`.

Always run the program from the repository root.

Usage:
- `dotnet authors --version` - print the program version.
- `dotnet authors --help` (or `-h`, `-?`) - print the help message; also works for a command, e.g. `dotnet authors commits --help`.
- `dotnet authors [authors] --source <git|reuse> --format json [--output <file-path> [--verify]] [--include-files] [file]` - print authors contributed to a file (or all files in repo by default) in JSON format. `authors` is the default command, so it may be omitted. `--format` is mandatory.
  - `--source git` collects the commit authors, with their emails as contact addresses.
  - `--source reuse` collects the copyright holders from the [REUSE][reuse.spec] metadata of the files, merging their copyright years and contact addresses (taken as-is).
  - `--output <file-path>` writes the JSON into the file (overwriting it) instead of the standard output.
  - `--verify` (requires `--output`) doesn't write the file: instead, it checks that the file matches the current data (matching authors by name and contact set, and ignoring formatting and ordering). Exits with code 0 if it does, 3 if it doesn't (printing the differences), and 4 if the file can't be read or parsed.
  - `--include-files` adds the list of files authored by each author.
- `dotnet authors [authors] --source git --format reuse [--verify] [file]` - write the commit authors to the [REUSE][reuse.spec] metadata of a file (or all files in the repository by default), according to the configuration file `dotnet-authors.yml` in the repository root (see below). `--output` and `--include-files` are not supported with this format.
  - `--verify` doesn't update the files: instead, it checks that their metadata matches the current data. Exits with code 0 if it does, and 3 if it doesn't (printing the files to update).

  Configuration file example:
  ```yaml
  # The group author: the copyright holder representing all the contributors of the project.
  # Required if groupingMode is anything other than NoGrouping; must not be set for NoGrouping.
  defaultAuthorGroup: "Example contributors <https://example.com/project>"
  # How the contributions are attributed to the group author. Optional, NoGrouping by default.
  groupingMode: GroupNewContributions
  ```

  The configuration file is optional: without it, the grouping mode is `NoGrouping` and there's no group author. The available grouping modes are:
  - `NoGrouping` (default) - the group author is not used: the contributors are written as they are;
  - `GroupNewAuthors` - the group author is introduced instead of the new lines that would otherwise be added into the author list;
  - `GroupNewContributions` - the group author is introduced in case a new year has to be added to an existing author, or a new author has to be added;
  - `GroupChangedAuthors` - same as `GroupNewContributions`, and also removes the existing entries of the authors who contribute in a new year, moving their years to the group author;
  - `GroupEverything` - the contribution info of all the files is rewritten to only include the group author.

  Output example:
  ```json
  { "authors": [{ "name": "Jane Doe", "years": ["2024-2026"], "contact": ["jane@example.com"], "files": ["README.md"] }] }
  ```
  The `years` field is only printed for `--source reuse`, and `files` only with `--include-files`.
- `dotnet authors commits [file]` - print commits contributed to a file (or all files in repo by default).

Exit codes: 0 on success, 1 on an unexpected error, 2 on invalid command-line arguments; `--verify` adds 3 and 4 (see above).

GitHub Action
-------------
The tool is also available as a GitHub action. By default, it verifies that the authors file (`authors.json` in the repository root) is up to date, failing the step if it isn't:
```yaml
jobs:
  authors:
    runs-on: ubuntu-latest
    steps:
      - name: Check out the sources
        uses: actions/checkout@v7
        with:
          fetch-depth: 0 # only required for the git source
      - name: Verify the authors file
        uses: ForNeVeR/dotnet-authors/action@v0.0.0
        with:
          source: git
```

To generate or update the file, run the tool locally (`dotnet authors --source git --format json --output authors.json`), or run the action with `verify: false`.

### Inputs

| Input               | Description                                                                                        | Required | Default        |
|---------------------|----------------------------------------------------------------------------------------------------|----------|----------------|
| `source`            | Source of the author information: `git` or `reuse` (see `--source` above).                         | Yes      |                |
| `format`            | Output format. Only `json` is supported for now.                                                   | No       | `json`         |
| `output`            | Path to the authors file, relative to the repository root. Empty string prints to standard output. | No       | `authors.json` |
| `verify`            | Check that the authors file is up to date instead of writing it (see `--verify` above).            | No       | `true`         |
| `include-files`     | Include the list of files authored by each author.                                                 | No       | `false`        |
| `build-from-source` | Build the tool from the action sources instead of installing the NuGet package.                    | No       | `false`        |
| `version`           | Version of the NuGet package to install (when `build-from-source` is `false`).                     | No       | `0.0.0`        |

### Notes
- The action runs the tool in the repository root (the default working directory), so the `output` path is resolved relative to it.
- The action installs the .NET SDK it requires during its execution. This SDK doesn't depend on the `global.json` file in your repository (if any), but it modifies the environment of the subsequent steps, so it's recommended to isolate the action from other build steps in your CI.
- The `git` source requires the full repository history, so check out the sources with `fetch-depth: 0`.
- If the verification fails, the action prints the differences and fails the step (with exit code 3 if the file doesn't match the current data, and 4 if it can't be read).
- `build-from-source: true` is primarily used for integration testing of the action itself.

Versioning Policy
-----------------
This project's versioning follows the [Semantic Versioning 2.0.0][semver] specification.

When considering compatible changes, we currently consider the project's public API is the command-line interface:
- the way of running the project (e.g., the executable file name),
- the input arguments,
- the input data formats,
- the output data format,
- the program exit code.

Documentation
-------------
- [Changelog][docs.changelog]
- [Contributor Guide][docs.contributing]
- [Maintainer Guide][docs.maintaining]

License
-------
The project is distributed under the terms of [the MIT license][docs.license].

The license indication in the project's sources is compliant with the [REUSE specification v3.3][reuse.spec].

[andivionian-status-classifier]: https://andivionian.fornever.me/v1/#status-zero-
[docs.changelog]: CHANGELOG.md
[docs.contributing]: CONTRIBUTING.md
[docs.license]: LICENSE.txt
[docs.maintaining]: MAINTAINING.md
[nuget.badge]: https://img.shields.io/nuget/v/FVNever.DotNetAuthors
[nuget.page]: https://www.nuget.org/packages/FVNever.DotNetAuthors
[reuse.spec]: https://reuse.software/spec-3.3/
[semver]: https://semver.org/spec/v2.0.0.html
[status-zero]: https://img.shields.io/badge/status-zero-lightgrey.svg
