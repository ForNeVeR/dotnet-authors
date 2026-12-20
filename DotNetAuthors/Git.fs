// SPDX-FileCopyrightText: 2025 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

module DotNetAuthors.Git

open System.Collections.Generic
open System.Threading.Tasks
open DotNetAuthors.Commits
open FSharp.Control
open Fenrir.Git
open Fenrir.Git.Metadata
open JetBrains.Lifetimes
open Microsoft.Extensions.Logging
open TruePath

type Repository(root: AbsolutePath) =
    member val Root = root
    member val DotGit = root / ".git" |> LocalPath

let ReadCommits (logger: ILogger) (repository: Repository): Task<string[]> = task {
    let! head = Refs.ReadHead repository.DotGit
    let headCommit = ValueOption.ofObj head |> ValueOption.map _.CommitObjectId
    logger.LogTrace(
        "Head commit {Commit}.",
        headCommit |> ValueOption.map string |> ValueOption.defaultValue "not found"
    )
    return!
        headCommit
        |> ValueOption.toArray
        |> AsyncSeq.ofSeq
        |> AsyncSeq.collect(fun hash ->
            Commits.TraverseCommits(repository.DotGit, hash)
        )
        |> AsyncSeq.map(_.Hash.ToString())
        |> AsyncSeq.toArrayAsync
}

/// <summary>
/// Walks the history starting from <paramref name="startCommit"/>, and calls <paramref name="mergeState"/> for every
/// commit with the paths it changed. Only the paths that still lead to a file existing in the start commit are
/// reported: the history of deleted files, and the history preceding the creation of a file, is ignored.
/// </summary>
let private ProcessFiles (repository: Repository)
                         (startCommit: Sha1Hash)
                         mergeState = task {
    return! Lifetime.UsingAsync(fun lt -> task {
        let index = PackIndex(lt, repository.DotGit)
        let resultMap = Dictionary()

        let trees = Dictionary<Sha1Hash, IReadOnlyDictionary<LocalPath, Sha1Hash>>()
        let readFiles(hash: Sha1Hash) = task {
            match trees.TryGetValue hash with
            | true, files -> return files
            | false, _ ->
                let! commit = Commits.ReadCommit(index, repository.DotGit, hash)
                let! tree = Trees.ReadFull index repository.DotGit commit
                trees.Add(hash, tree.Files)
                return tree.Files
        }

        // For every commit to process: the paths (as named in that commit) that still lead to a file in the start
        // commit. Contains no empty sets.
        let pending = Dictionary<Sha1Hash, HashSet<LocalPath>>()
        let! startFiles = readFiles startCommit
        if startFiles.Count > 0 then
            pending.Add(startCommit, HashSet startFiles.Keys)

        // TraverseCommits guarantees that a commit is returned before any of its parents, so by the time a commit is
        // reached, all of its children have already contributed to its pending paths.
        use commits = Commits.TraverseCommits(repository.DotGit, startCommit).GetAsyncEnumerator()
        let moveNext() = if pending.Count > 0 then commits.MoveNextAsync() else ValueTask<bool> false
        while! moveNext() do
            let commit = commits.Current

            match pending.TryGetValue commit.Hash with
            | false, _ -> ()
            | true, livePaths ->
                pending.Remove commit.Hash |> ignore
                let parents = Array.distinct commit.Body.Parents
                let! files = readFiles commit.Hash
                let parentFiles = ResizeArray()
                for parent in parents do
                    let! files = readFiles parent
                    parentFiles.Add files

                let changed = Trees.ChangedPaths livePaths files parentFiles
                mergeState resultMap changed commit

                // A path not present in a parent was created by this commit (relative to that parent), so the
                // parent's history doesn't belong to it. Deleted files are never live.
                // TODO: This is the place to track renames: map the path to its name in the parent instead.
                for parent, parentFiles in Seq.zip parents parentFiles do
                    for path in livePaths do
                        if parentFiles.ContainsKey path then
                            match pending.TryGetValue parent with
                            | true, set -> set.Add path |> ignore
                            | false, _ -> pending.Add(parent, HashSet [| path |])

            // All the children of this commit have already been processed, so its tree won't be needed again.
            trees.Remove commit.Hash |> ignore

        return resultMap
    })
}

let GetCommitsPerFile (repository: Repository)
                      (startCommit: Sha1Hash)
                      : Task<Dictionary<LocalPath, ResizeArray<Sha1Hash>>> =
    let mergeState (map: IDictionary<LocalPath, ResizeArray<Sha1Hash>>) newFiles (newCommit: Commit) =
        for file in newFiles do
            let array =
                match map.TryGetValue file with
                | true, array -> array
                | false, _ ->
                    let array = ResizeArray()
                    map.Add(file, array)
                    array
            array.Add newCommit.Hash

    ProcessFiles repository startCommit mergeState

let GetContributorsPerFile (repository: Repository)
                           (startCommit: Sha1Hash)
                           : Task<Dictionary<LocalPath, HashSet<GitContribution>>> =
    let mergeState (map: IDictionary<LocalPath, HashSet<GitContribution>>) newFiles (newCommit: Commit) =
        for file in newFiles do
            let set =
                match map.TryGetValue file with
                | true, set -> set
                | false, _ ->
                    let set = HashSet()
                    map.Add(file, set)
                    set
            GetContributors newCommit
            |> Seq.iter(set.Add >> ignore)

    ProcessFiles repository startCommit mergeState
