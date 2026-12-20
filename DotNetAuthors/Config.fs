// SPDX-FileCopyrightText: 2025-2026 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

namespace DotNetAuthors

open System
open System.Threading.Tasks
open TruePath
open TruePath.SystemIo
open YamlDotNet.Serialization
open YamlDotNet.Serialization.NamingConventions

/// Kind of the grouping mode, as written in the configuration file (see <see cref="T:DotNetAuthors.GroupingMode"/>).
type GroupingModeKind =
    /// The group author is not used: the contributors are written as they are. This is the default mode.
    | NoGrouping = 0
    /// The group author is introduced instead of the new lines that would otherwise be added into the author list.
    | GroupNewAuthors = 1
    /// The group author is introduced in case a new year has to be added to an existing author, or a new author has to
    /// be added.
    | GroupNewContributions = 2
    /// Same as <see cref="F:DotNetAuthors.GroupingModeKind.GroupNewContributions"/>, and also removes the existing
    /// entries of the authors who contribute in a new year, moving their years to the group author.
    | GroupChangedAuthors = 3
    /// The contribution info of all the files is rewritten to only include the group author.
    | GroupEverything = 4

// DTO for YAML deserialization
[<AllowNullLiteral>]
type ConfigDto() =
    member val DefaultAuthorGroup = null : string | null with get, set
    member val GroupingMode = GroupingModeKind.NoGrouping with get, set

/// Determines how the contributions are attributed to the group author (the group for all the authors in the
/// repository) when updating the REUSE metadata of the files.
type GroupingMode =
    /// The group author is not used: the contributors are written as they are. This is the default mode.
    | NoGrouping
    /// The group author is introduced instead of the new lines that would otherwise be added into the author list.
    | GroupNewAuthors of DefaultAuthorGroup: string
    /// The group author is introduced in case a new year has to be added to an existing author, or a new author has to
    /// be added.
    | GroupNewContributions of DefaultAuthorGroup: string
    /// Same as <c>GroupNewContributions</c>, and also removes the existing entries of the authors who contribute in a
    /// new year, moving their years to the group author.
    | GroupChangedAuthors of DefaultAuthorGroup: string
    /// The contribution info of all the files is rewritten to only include the group author.
    | GroupEverything of DefaultAuthorGroup: string

    /// Reads the configuration from the file. Returns <c>NoGrouping</c> if the file doesn't exist or is empty.
    static member Read(path: AbsolutePath): Task<GroupingMode> = task {
        if not(path.ExistsFile()) then return NoGrouping else

        let! text = path.ReadAllTextAsync()
        let deserializer =
            DeserializerBuilder()
                .WithNamingConvention(CamelCaseNamingConvention.Instance)
                .IgnoreUnmatchedProperties()
                .Build()

        match deserializer.Deserialize<ConfigDto>(text) with
        | null -> return NoGrouping
        | parsed ->

        let mode = parsed.GroupingMode
        if not(Enum.IsDefined mode) then
            failwith $"groupingMode has an unknown value: {mode}."

        match mode, parsed.DefaultAuthorGroup with
        | GroupingModeKind.NoGrouping, null -> return NoGrouping
        | GroupingModeKind.NoGrouping, _ ->
            return failwith "defaultAuthorGroup must not be set when groupingMode is NoGrouping."
        | _, group when String.IsNullOrWhiteSpace group ->
            return failwith $"defaultAuthorGroup is required when groupingMode is {mode}."
        | _, group ->

        let group = nonNull group
        return
            match mode with
            | GroupingModeKind.GroupNewAuthors -> GroupNewAuthors group
            | GroupingModeKind.GroupNewContributions -> GroupNewContributions group
            | GroupingModeKind.GroupChangedAuthors -> GroupChangedAuthors group
            | GroupingModeKind.GroupEverything -> GroupEverything group
            | other -> failwith $"groupingMode has an unknown value: {other}."
    }
