// SPDX-FileCopyrightText: 2026 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

module DotNetAuthors.Reuse

open System.Threading.Tasks
open DotNetAuthors.Authors
open DotNetAuthors.Json
open FVNever.Reuse
open TruePath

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
/// <param name="includeFiles">
/// Whether to include the list of files (relative to <paramref name="root"/>) mentioning each copyright holder.
/// </param>
/// <returns>
/// The copyright holders grouped by name and sorted by it, each with merged copyright years and distinct contact
/// addresses (taken as-is from the copyright notices).
/// </returns>
let CollectAuthors (root: AbsolutePath) (filter: LocalPath -> bool) (includeFiles: bool): Task<AuthorsGroup> = task {
    let! entries = ReuseDirectory.ReadEntries root
    let records =
        entries
        |> Seq.map(fun entry -> entry, entry.Path.RelativeTo root)
        |> Seq.filter(fun (_, path) -> filter path)
        |> Seq.collect(fun (entry, path) ->
            entry.CopyrightNotices
            |> Seq.map(fun notice -> {
                Name = notice.HolderName
                Contact = notice.ContactAddress
                Years = notice.Years
                File = path
            })
        )
    return Aggregate true includeFiles records
}
