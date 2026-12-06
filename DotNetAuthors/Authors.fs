// SPDX-FileCopyrightText: 2026 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

module DotNetAuthors.Authors

open System.Collections.Generic
open DotNetAuthors.Json
open FVNever.Reuse
open TruePath

/// A fact that an author has contributed to a file.
type Authorship = {
    Name: string
    Contact: string | null
    Years: CopyrightNotice.YearItem seq
    /// Path relative to the repository root.
    File: LocalPath
}

let private FormatYear(item: CopyrightNotice.YearItem): string =
    match item with
    | :? CopyrightNotice.YearItem.SingleYear as year -> string year.Year
    | :? CopyrightNotice.YearItem.YearRange as range -> $"{range.StartYear}-{range.EndYear}"
    | other -> failwith $"Unknown year item: {other}."

let private FormatPath(path: LocalPath): string =
    path.Value.Replace('\\', '/')

let private AggregateAuthor (includeYears: bool) (includeFiles: bool) (name: string, records: Authorship seq): Author =
    let records = Seq.toArray records
    let years: string[] | null =
        if includeYears then
            CopyrightNotice.YearItem.MergeCompact(records |> Seq.collect _.Years, Seq.empty)
            |> Seq.map FormatYear
            |> Seq.toArray
        else null
    let contacts =
        records
        |> Seq.choose(fun record ->
            match record.Contact with
            | null -> None
            | contact -> Some contact
        )
        |> Seq.distinct
        |> Seq.sort
        |> Seq.toArray
    let files: string[] | null =
        if includeFiles then
            records
            |> Seq.map(fun record -> FormatPath record.File)
            |> Seq.distinct
            |> Seq.sort
            |> Seq.toArray
        else null
    { Name = name; Years = years; Contact = contacts; Files = files }

/// <summary>Groups the authorship records by author name.</summary>
/// <param name="includeYears">
/// Whether to merge and include the copyright years. If <c>false</c>, the years are omitted from the result.
/// </param>
/// <param name="includeFiles">Whether to include the list of files authored by each author.</param>
/// <param name="records">The authorship records to group.</param>
let Aggregate (includeYears: bool) (includeFiles: bool) (records: Authorship seq): AuthorsGroup =
    let authors =
        records
        |> Seq.groupBy _.Name
        |> Seq.map(AggregateAuthor includeYears includeFiles)
        |> Seq.sortBy _.Name
        |> Seq.toArray
    { Authors = authors }

/// A difference between the expected and the actual author data.
type AuthorDifference =
    /// The author is expected but absent from the actual data.
    | Missing of name: string
    /// The author is present in the actual data but not expected.
    | Unexpected of name: string
    /// The author is present in both, but with different contents.
    | Changed of name: string
    /// The actual data lists the author more than once.
    | Duplicate of name: string

/// <summary>Compares the author data, matching the authors by name and ignoring their order.</summary>
/// <param name="expected">The expected author data.</param>
/// <param name="actual">The actual author data to check.</param>
/// <returns>The differences found; empty if the data match.</returns>
let Compare (expected: AuthorsGroup) (actual: AuthorsGroup): AuthorDifference[] =
    let differences = ResizeArray()
    let actualByName = Dictionary<string, Author>()
    for author in actual.Authors do
        if not(actualByName.TryAdd(author.Name, author)) then
            differences.Add(Duplicate author.Name)

    let processedNames = HashSet<string>()
    for author in expected.Authors do
        processedNames.Add author.Name |> ignore
        match actualByName.TryGetValue author.Name with
        | false, _ -> differences.Add(Missing author.Name)
        | true, actualAuthor when actualAuthor <> author -> differences.Add(Changed author.Name)
        | true, _ -> ()

    for author in actual.Authors do
        if processedNames.Add author.Name then
            differences.Add(Unexpected author.Name)

    differences.ToArray()
