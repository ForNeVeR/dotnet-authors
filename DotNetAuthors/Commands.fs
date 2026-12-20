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

let private NoticeHolder(notice: CopyrightNotice): HolderKey = struct(notice.HolderName, notice.ContactAddress)

let private Covers (items: CopyrightNotice.YearItem seq) (year: int) =
    items |> Seq.exists(fun item ->
        let start, finish = YearBounds item
        start <= year && year <= finish
    )

let private ToYearItems(years: int seq): CopyrightNotice.YearItem seq =
    years |> Seq.map(fun y -> CopyrightNotice.YearItem.SingleYear y :> CopyrightNotice.YearItem)

/// Creates a notice for the holder (e.g. "Name <contact>") covering all the passed years.
let private CreateNotice (holder: string) (existingYears: CopyrightNotice.YearItem seq) (newYears: CopyrightNotice.YearItem seq) =
    let merged =
        match CopyrightNotice.YearItem.MergeExpansive(existingYears, newYears) with
        | null -> failwithf $"Cannot determine the copyright years for {holder}."
        | item -> item
    CopyrightNotice.Parse $"{FormatYears merged} {holder}" // TODO: Make the CopyrightNotice constructor public in dotnet-reuse.

/// <summary>
/// Updates the copyright statements of a file to cover all the passed contributors, according to the grouping mode
/// from the configuration.
/// </summary>
/// <remarks>
/// <para>
/// The existing notices are grouped by the copyright holder (name and contact address). For each contributor
/// (identified by name and e-mail), the group with the same holder is looked up. If it already covers every
/// contribution year, nothing is changed for this contributor. Otherwise, the years are added depending on the grouping
/// mode:
/// <list type="bullet">
/// <item><see cref="F:DotNetAuthors.GroupingMode.NoGrouping"/>: the contributor's group is replaced by a single notice
/// whose year range covers both the existing and the new years; if there was no such group, a new one is added.</item>
/// <item><see cref="F:DotNetAuthors.GroupingMode.GroupNewAuthors"/>: same as above for the contributors already
/// present in the notices; the years of new contributors are added to the group author instead.</item>
/// <item><see cref="F:DotNetAuthors.GroupingMode.GroupNewContributions"/>: the existing notices are kept intact; any
/// year not covered either by the contributor's own notices or by the group author is added to the group author.</item>
/// <item><see cref="F:DotNetAuthors.GroupingMode.GroupChangedAuthors"/>: same as above, but the contributor's own
/// notices are also removed, with their years moved to the group author.</item>
/// <item><see cref="F:DotNetAuthors.GroupingMode.GroupEverything"/>: all the notices are replaced by a single group
/// author notice covering all the existing and the new years.</item>
/// </list>
/// </para>
/// <para>
/// If anything has been changed, the resulting notices are ordered by the first contribution date of their holder.
/// Holders without any contribution years go first, in their original order.
/// </para>
/// </remarks>
/// <returns>The updated copyright notices, or an empty array if no update is required.</returns>
let UpdateCopyrightStatements (config: Config)
                              (existingNotices: CopyrightNotice seq)
                              (contributors: GitContribution seq): CopyrightNotice[] =
    let mode = config.GroupingMode
    let groupAuthor =
        match mode, config.DefaultAuthorGroup with
        | GroupingMode.NoGrouping, _ -> ""
        | _, null -> failwith $"defaultAuthorGroup is required when groupingMode is {mode}."
        | _, group -> group
    let groupKey =
        if mode = GroupingMode.NoGrouping then ValueNone
        else ValueSome(NoticeHolder(CopyrightNotice.Parse groupAuthor))

    let existingNotices = Seq.toArray existingNotices
    let contributors = Seq.toArray contributors

    if mode = GroupingMode.GroupEverything then
        let contributionYears = contributors |> Array.map _.Date.Year |> Array.distinct
        let isAlreadyGrouped =
            match existingNotices with
            | [| notice |] -> ValueSome(NoticeHolder notice) = groupKey && Array.forall (Covers notice.Years) contributionYears
            | _ -> false
        if isAlreadyGrouped then Array.empty
        else
            let existingYears = existingNotices |> Seq.collect _.Years
            [| CreateNotice groupAuthor existingYears (ToYearItems contributionYears) |]
    else

    let groups = OrderedDictionary<HolderKey, ResizeArray<CopyrightNotice>>()
    for notice in existingNotices do
        let key = NoticeHolder notice
        match groups.GetValueOrDefault key with
        | null -> groups.Add(key, ResizeArray [| notice |])
        | group -> group.Add notice

    let existingYears key =
        match groups.GetValueOrDefault key with
        | null -> Array.empty
        | group -> group |> Seq.collect _.Years |> Seq.toArray

    /// Replaces the holder's group with a single notice covering both the existing and the new years.
    let addYears (key: HolderKey) (holder: string) (newYears: CopyrightNotice.YearItem seq) =
        groups[key] <- ResizeArray [| CreateNotice holder (existingYears key) newYears |]

    let addGroupYears(newYears: CopyrightNotice.YearItem seq) =
        match groupKey with
        | ValueSome key -> addYears key groupAuthor newYears
        | ValueNone -> failwith "Group author is not defined."

    /// Filters out the years already covered by the group author.
    let notCoveredByGroup(years: int[]) =
        match groupKey with
        | ValueSome key ->
            let groupYears = existingYears key
            years |> Array.filter(not << Covers groupYears)
        | ValueNone -> years

    let mutable changed = false
    for struct(name, email), contributions in contributors |> Seq.groupBy(fun c -> struct(c.Name, c.Email)) do
        let key: HolderKey = struct(name, email)
        let holder = $"{name} <{email}>"
        let years = contributions |> Seq.map _.Date.Year |> Seq.distinct |> Seq.toArray
        let ownYears = existingYears key
        let isKnownAuthor = groups.ContainsKey key
        let uncoveredByOwn = years |> Array.filter(not << Covers ownYears)

        match mode with
        | GroupingMode.NoGrouping ->
            if uncoveredByOwn.Length > 0 then
                addYears key holder (ToYearItems years)
                changed <- true
        | GroupingMode.GroupNewAuthors ->
            if isKnownAuthor then
                if uncoveredByOwn.Length > 0 then
                    addYears key holder (ToYearItems years)
                    changed <- true
            else
                let uncovered = notCoveredByGroup uncoveredByOwn
                if uncovered.Length > 0 then
                    addGroupYears(ToYearItems uncovered)
                    changed <- true
        | GroupingMode.GroupNewContributions ->
            let uncovered = notCoveredByGroup uncoveredByOwn
            if uncovered.Length > 0 then
                addGroupYears(ToYearItems uncovered)
                changed <- true
        | GroupingMode.GroupChangedAuthors ->
            let uncovered = notCoveredByGroup uncoveredByOwn
            if uncovered.Length > 0 then
                groups.Remove key |> ignore
                addGroupYears(Seq.append ownYears (ToYearItems uncovered))
                changed <- true
        | other -> failwith $"Unsupported grouping mode: {other}."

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
let PatchMetadata (config: Config)
                  (metadata: ReuseFileEntry seq)
                  (authors: IReadOnlyDictionary<AbsolutePath, #seq<GitContribution>>): ReuseFileEntry seq =
    seq {
        let coveredPaths = HashSet()
        for entry in metadata do
            coveredPaths.Add entry.Path |> ignore
            match authors.TryGetValue entry.Path with
            | false, _ -> ()
            | true, contributors ->
                let notices = UpdateCopyrightStatements config entry.CopyrightNotices contributors
                if not <| Array.isEmpty notices then
                    yield ReuseFileEntry(entry.Path, entry.LicenseIdentifiers, ImmutableArray.ToImmutableArray notices)

        for KeyValue(path, contributors) in authors do
            if not(coveredPaths.Contains path) then
                let notices = UpdateCopyrightStatements config Seq.empty contributors
                if not <| Array.isEmpty notices then
                    yield ReuseFileEntry(path, ImmutableArray<string>.Empty, ImmutableArray.ToImmutableArray notices)
    }

let private ApplyMetadata (metadata: ReuseFileEntry seq) = task {
    for meta in metadata  do
        do! meta.UpdateFileContents()
}

/// <summary>
/// Returns the metadata entries that should be updated to reflect the current authors in the repository.
/// </summary>
/// <param name="files">The files (relative to the repository root) to process, or <c>None</c> to process all the files
/// in the repository.</param>
let ComputeMetadataPatch(config: Config,
                         repository: Git.Repository,
                         files: LocalPath seq option): Task<ReuseFileEntry[]> = task {
    let! headCommit = Refs.ReadHead repository.DotGit
    match headCommit with
    | null -> return failwithf $"Cannot determine HEAD commit in repository \"{repository.DotGit.Value}\"."
    | headCommit ->

    let! currentMetadata = ReuseDirectory.ReadEntries repository.Root
    let! actualContributors = Git.GetContributorsPerFile repository headCommit.CommitObjectId files
    let mappedContributions = Dictionary()
    for kvp in actualContributors do
        let path = repository.Root / kvp.Key
        let contributors = kvp.Value
        mappedContributions.Add(path, contributors)

    return PatchMetadata config currentMetadata mappedContributions |> Seq.toArray
}

/// <param name="files">The files (relative to the repository root) to process, or <c>None</c> to process all the files
/// in the repository.</param>
let WriteAuthorMetadata(config: Config, repository: Git.Repository, files: LocalPath seq option): Task = task {
    let! patch = ComputeMetadataPatch(config, repository, files)
    return! ApplyMetadata patch
}
