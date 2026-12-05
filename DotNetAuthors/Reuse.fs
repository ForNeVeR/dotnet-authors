// SPDX-FileCopyrightText: 2026 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

module DotNetAuthors.Reuse

open System.Threading.Tasks
open DotNetAuthors.Json
open FVNever.Reuse
open TruePath

let private FormatYear(item: CopyrightNotice.YearItem): string =
    match item with
    | :? CopyrightNotice.YearItem.SingleYear as year -> string year.Year
    | :? CopyrightNotice.YearItem.YearRange as range -> $"{range.StartYear}-{range.EndYear}"
    | other -> failwith $"Unknown year item: {other}."

let private CollectAuthor(name: string, notices: CopyrightNotice seq): Author =
    let notices = Seq.toArray notices
    let years =
        CopyrightNotice.YearItem.MergeCompact(notices |> Seq.collect _.Years, Seq.empty)
        |> Seq.map FormatYear
        |> Seq.toArray
    let contacts =
        notices
        |> Seq.choose(fun notice ->
            match notice.ContactAddress with
            | null -> None
            | address -> Some address
        )
        |> Seq.distinct
        |> Seq.map(fun address -> { Url = address })
        |> Seq.toArray
    { Name = name; Years = years; Contact = contacts }

/// <summary>
/// Collects the copyright holders from the REUSE metadata of all the files in the <paramref name="root"/> directory
/// accepted by the <paramref name="filter"/>.
/// </summary>
/// <param name="root">
/// The directory to scan for REUSE metadata (usually the repository root). All the files inside it are processed
/// according to the REUSE specification, including <c>.license</c> sidecar files and <c>REUSE.toml</c> annotations.
/// </param>
/// <param name="filter">
/// A predicate receiving a file path relative to <paramref name="root"/>; only the metadata of the files for which it
/// returns <c>true</c> is collected.
/// </param>
/// <returns>
/// The copyright holders grouped by name and sorted by it, each with merged copyright years and distinct contact
/// addresses (taken as-is from the copyright notices).
/// </returns>
let CollectAuthors (root: AbsolutePath) (filter: LocalPath -> bool): Task<AuthorsGroup> = task {
    let! entries = ReuseDirectory.ReadEntries root
    let filteredEntries = entries |> Seq.filter(fun entry -> filter(entry.Path.RelativeTo root))
    let combined = ReuseFileEntry.CombineEntries(root, filteredEntries)
    let authors =
        combined.CopyrightNotices
        |> Seq.groupBy _.HolderName
        |> Seq.map CollectAuthor
        |> Seq.sortBy _.Name
        |> Seq.toArray
    return { Authors = authors }
}
