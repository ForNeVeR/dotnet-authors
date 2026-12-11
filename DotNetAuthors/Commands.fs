// SPDX-FileCopyrightText: 2025 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

module DotNetAuthors.Commands

open System
open System.Collections.Generic
open System.Collections.Immutable
open System.Threading.Tasks
open DotNetAuthors.Commits
open FVNever.Reuse
open Fenrir.Git
open TruePath

let private YearBounds(item: CopyrightNotice.YearItem): int * int =
    match item with
    | :? CopyrightNotice.YearItem.SingleYear as y -> y.Year, y.Year
    | :? CopyrightNotice.YearItem.YearRange as r -> min r.StartYear r.EndYear, max r.StartYear r.EndYear
    | other -> failwithf $"Unknown year item: {other}."

let private FormatYears(item: CopyrightNotice.YearItem): string =
    match YearBounds item with
    | start, finish when start = finish -> string start
    | start, finish -> $"{start}-{finish}"

type private HolderKey = (struct(string * (string | null)))

/// <summary>
/// Updates the copyright statements of a file to cover all the passed contributors.
/// </summary>
/// <remarks>
/// <para>
/// The existing notices are grouped by the copyright holder (name and contact address). For each contributor
/// (identified by name and e-mail), the group with the same holder is looked up. If it already covers every
/// contribution year, nothing is changed for this contributor. Otherwise, the whole group is replaced by a single
/// notice whose year range covers both the existing and the new years; if there was no such group, a new one is added.
/// </para>
/// <para>
/// If anything has been changed, the resulting notices are ordered by the first contribution date of their holder.
/// Holders without any contribution years go first, in their original order.
/// </para>
/// </remarks>
/// <returns>The updated copyright notices, or an empty array if no update is required.</returns>
let UpdateCopyrightStatements (existingNotices: CopyrightNotice seq)
                              (contributors: GitContribution seq): CopyrightNotice[] =
    // TODO: Support updating to the group copyright owner, replacing the existing statements.
    let groups = OrderedDictionary<HolderKey, ResizeArray<CopyrightNotice>>()
    for notice in existingNotices do
        let key: HolderKey = struct(notice.HolderName, notice.ContactAddress)
        match groups.GetValueOrDefault key with
        | null -> groups.Add(key, ResizeArray [| notice |])
        | group -> group.Add notice

    let mutable changed = false
    for struct(name, email), contributions in contributors |> Seq.groupBy(fun c -> struct(c.Name, c.Email)) do
        let key: HolderKey = struct(name, email)
        let contributions = Seq.toArray contributions
        let years = contributions |> Array.map _.Date.Year |> Array.distinct
        let mutable group = Unchecked.defaultof<_>
        let existingYears =
            if groups.TryGetValue(key, &group) then group |> Seq.collect _.Years |> Seq.toArray
            else Array.empty
        let isCovered year =
            existingYears |> Array.exists(fun item ->
                let start, finish = YearBounds item
                start <= year && year <= finish
            )
        if not(Array.forall isCovered years) then
            let newYears = years |> Seq.map(fun y -> CopyrightNotice.YearItem.SingleYear y :> CopyrightNotice.YearItem)
            let merged =
                match CopyrightNotice.YearItem.MergeExpansive(existingYears, newYears) with
                | null -> failwithf $"Cannot determine the copyright years for {name} <{email}>."
                | item -> item
            let newNotice = CopyrightNotice.Parse $"{FormatYears merged} {name} <{email}>" // TODO: Make the CopyrightNotice constructor public in dotnet-reuse.
            groups[key] <- ResizeArray [| newNotice |]
            changed <- true

    if not changed then Array.empty
    else
        let years(notice: CopyrightNotice) =
            let mutable minYear = None
            let mutable maxYear = None
            for item in notice.Years do
                let start, finish = YearBounds item
                if minYear.IsNone || start < minYear.Value then minYear <- Some start
                if maxYear.IsNone || finish > maxYear.Value then maxYear <- Some finish

            let defaultMin = Option.defaultValue Int32.MinValue
            defaultMin minYear, defaultMin maxYear

        groups
        |> Seq.collect _.Value
        |> Seq.sortBy(fun notice -> years notice, notice.HolderName, notice.ContactAddress)
        |> Seq.toArray

/// <summary>
/// Accepts data from files and from the metadata source; returns the collection of entries that should be updated.
/// </summary>
/// <remarks>
/// Files without any metadata but with contributors get new entries (without license identifiers). Files with metadata
/// but without contributors are left unchanged.
/// </remarks>
let PatchMetadata (metadata: ReuseFileEntry seq)
                  (authors: IReadOnlyDictionary<AbsolutePath, #seq<GitContribution>>): ReuseFileEntry seq =
    seq {
        let coveredPaths = HashSet()
        for entry in metadata do
            coveredPaths.Add entry.Path |> ignore
            match authors.TryGetValue entry.Path with
            | false, _ -> ()
            | true, contributors ->
                let notices = UpdateCopyrightStatements entry.CopyrightNotices contributors
                if not <| Array.isEmpty notices then
                    yield ReuseFileEntry(entry.Path, entry.LicenseIdentifiers, ImmutableArray.ToImmutableArray notices)

        for KeyValue(path, contributors) in authors do
            if not(coveredPaths.Contains path) then
                let notices = UpdateCopyrightStatements Seq.empty contributors
                if not <| Array.isEmpty notices then
                    yield ReuseFileEntry(path, ImmutableArray<string>.Empty, ImmutableArray.ToImmutableArray notices)
    }

let private ApplyMetadata (metadata: ReuseFileEntry seq) = task {
    for meta in metadata  do
        do! meta.UpdateFileContents()
}

/// Returns the metadata entries that should be updated to reflect the current authors in the repository.
let ComputeMetadataPatch(config: Config, repository: Git.Repository): Task<ReuseFileEntry[]> = task {
    let! headCommit = Refs.ReadHead repository.DotGit
    match headCommit with
    | null -> return failwithf $"Cannot determine HEAD commit in repository \"{repository.DotGit.Value}\"."
    | headCommit ->

    let! currentMetadata = ReuseDirectory.ReadEntries repository.Root
    let! actualContributors = Git.GetContributorsPerFile repository headCommit.CommitObjectId
    let mappedContributions = Dictionary()
    for kvp in actualContributors do
        let path = repository.Root / kvp.Key
        let contributors = kvp.Value
        mappedContributions.Add(path, contributors)

    ignore config // TODO: Pass to UpdateCopyrightStatements once it's implemented.
    return PatchMetadata currentMetadata mappedContributions |> Seq.toArray
}

let WriteAuthorMetadata(config: Config, repository: Git.Repository): Task = task {
    let! patch = ComputeMetadataPatch(config, repository)
    return! ApplyMetadata patch
}
