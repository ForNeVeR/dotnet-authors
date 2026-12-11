// SPDX-FileCopyrightText: 2025 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

module DotNetAuthors.Commands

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

/// <summary>
/// Updates the copyright statements of a file to cover all the passed contributors.
/// </summary>
/// <remarks>
/// For each contributor (identified by name and e-mail), the statements with the same holder name and contact address
/// are looked up. If they already cover every contribution year, nothing is changed for this contributor. Otherwise,
/// all of them are replaced by a single statement whose year range covers both the existing and the new years (in the
/// position of the first of them); if there were no such statements, a new one is appended.
/// </remarks>
/// <returns>The updated copyright notices, or <c>None</c> if no update is required.</returns>
let UpdateCopyrightStatements (existingNotices: CopyrightNotice seq)
                              (contributors: GitContribution seq): CopyrightNotice[] =
    // TODO: Support updating to the group copyright owner, replacing the existing statements.
    let mutable notices = Seq.toArray existingNotices
    let mutable changed = false
    for (name, email), contributions in contributors |> Seq.groupBy(fun c -> c.Name, c.Email) do
        let years = contributions |> Seq.map _.Date.Year |> Seq.distinct |> Seq.toArray
        let isMatching (n: CopyrightNotice) = n.HolderName = name && n.ContactAddress = email
        let existingYears = notices |> Seq.filter isMatching |> Seq.collect _.Years |> Seq.toArray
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
            let result = ResizeArray(notices.Length + 1)
            let mutable inserted = false
            for notice in notices do
                if not(isMatching notice) then result.Add notice
                elif not inserted then
                    result.Add newNotice
                    inserted <- true
            if not inserted then result.Add newNotice
            notices <- result.ToArray()
            changed <- true

    if changed then notices else Array.empty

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
