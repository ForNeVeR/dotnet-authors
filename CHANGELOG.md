<!--
SPDX-FileCopyrightText: 2024-2026 Friedrich von Never <friedrich@fornever.me>

SPDX-License-Identifier: MIT
-->

Changelog
=========
All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog][keep-a-changelog], and this project adheres to [Semantic Versioning][semver]. See [the README file][docs.readme] for more details on how it is versioned.

## [Unreleased] (0.1.0)
### Added
- New command line options:
  - `commits` to print commits modifying every file in the repository,
  - `authors --source git --format json` to print the commit authors of these files in JSON format,
  - `authors --source reuse --format json` to print the copyright holders (with their copyright years and contact addresses) collected from the REUSE metadata of the files in JSON format,
  - `authors --output <file-path>` to write the JSON into a file instead of the standard output,
  - `authors --output <file-path> --verify` to check that a previously written file is up to date,
  - `authors --include-files` to include the list of authored files into each author entry,
  - `authors --source git --format reuse` to write the commit authors to the REUSE metadata of the files, according to the `dotnet-authors.yml` configuration file,
  - `authors --source git --format reuse --verify` to check that the REUSE metadata of the files is up to date.

  `authors` is the default command, so it may be omitted: e.g., `dotnet authors --source reuse --format json`.
- Optional configuration file `dotnet-authors.yml` in the repository root, used by `authors --source git --format reuse`. It supports the following settings:
  - `defaultAuthorGroup`: the group author, representing all the contributors of the project;
  - `groupingMode`: how the contributions are attributed to the group author: `NoGrouping` (default), `GroupNewAuthors`, `GroupNewContributions`, `GroupChangedAuthors`, or `GroupEverything`. Any mode other than `NoGrouping` requires `defaultAuthorGroup`, and `NoGrouping` doesn't accept it.

  See the README file for details.
- GitHub action `ForNeVeR/dotnet-authors/action` to verify (by default) or generate the authors file. See the README file for details.

### Changed
- The tool now requires .NET 11 runtime.

## [0.0.0] - 2025-03-12
This is the first version of the tool. It does nothing, prepared to bootstrap the automated publishing process and leave an anchor to track further changes.

[docs.readme]: README.md
[keep-a-changelog]: https://keepachangelog.com/en/1.1.0/
[semver]: https://semver.org/spec/v2.0.0.html

[0.0.0]: https://github.com/ForNeVeR/dotnet-authors/releases/tag/v0.0.0
[Unreleased]: https://github.com/ForNeVeR/dotnet-authors/compare/v0.0.0...HEAD
