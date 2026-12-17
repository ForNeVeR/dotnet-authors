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
            |> AsyncSeq.ofAsyncEnum
        )
        |> AsyncSeq.map(_.Hash.ToString())
        |> AsyncSeq.toArrayAsync
}

/// Reads all the commits reachable from the start commit, and returns them in topological order: every commit goes
/// before any of its parents.
let private ReadCommitsTopologically (repository: Repository) (startCommit: Sha1Hash) = task {
    // NOTE: Commits.TraverseCommits doesn't guarantee the topological order in case of merge commits (it's a depth-first
    // traversal), so we have to sort the commits ourselves.
    // TODO: Fenrir should really guarantee this.
    let! commitList =
        Commits.TraverseCommits(repository.DotGit, startCommit)
        |> AsyncSeq.ofAsyncEnum
        |> AsyncSeq.toArrayAsync
    let commits = Dictionary<Sha1Hash, Commit>()
    for commit in commitList do
        commits[commit.Hash] <- commit

    let parents(commit: Commit) =
        commit.Body.Parents |> Array.distinct |> Array.map(fun hash -> commits[hash])

    let childCount = Dictionary<Sha1Hash, int>()
    for commit in commitList do
        for parent in parents commit do
            childCount[parent.Hash] <-
                match childCount.TryGetValue parent.Hash with
                | true, count -> count + 1
                | false, _ -> 1

    let result = ResizeArray(commitList.Length)
    let queue = Queue [| commits[startCommit] |]
    while queue.Count > 0 do
        let commit = queue.Dequeue()
        result.Add commit
        for parent in parents commit do
            let count = childCount[parent.Hash] - 1
            childCount[parent.Hash] <- count
            if count = 0 then queue.Enqueue parent

    return result, parents
}

/// <summary>
/// Walks the history starting from <paramref name="startCommit"/>, and calls <paramref name="mergeState"/> for every
/// commit with the paths it changed. Only the paths that still lead to a file existing in the start commit are
/// reported: the history of deleted files, and the history preceding the creation of a file, is ignored.
/// </summary>
let private ProcessFiles (repository: Repository)
                         (startCommit: Sha1Hash)
                         mergeState = task {
    let! commits, parents = ReadCommitsTopologically repository startCommit

    return! Lifetime.UsingAsync(fun lt -> task {
        let index = PackIndex(lt, repository.DotGit)
        let resultMap = Dictionary()

        let trees = Dictionary<Sha1Hash, IReadOnlyDictionary<LocalPath, Sha1Hash>>()
        let readFiles(commit: Commit) = task {
            match trees.TryGetValue commit.Hash with
            | true, files -> return files
            | false, _ ->
                let! tree = Trees.ReadFull index repository.DotGit commit
                trees.Add(commit.Hash, tree.Files)
                return tree.Files
        }

        // For every commit to process: the paths (as named in that commit) that still lead to a file in the start
        // commit. Contains no empty sets.
        let pending = Dictionary<Sha1Hash, HashSet<LocalPath>>()
        let! startFiles = readFiles commits[0]
        if startFiles.Count > 0 then
            pending.Add(startCommit, HashSet startFiles.Keys)

        let mutable i = 0
        while pending.Count > 0 && i < commits.Count do
            let commit = commits[i]
            i <- i + 1

            match pending.TryGetValue commit.Hash with
            | false, _ -> ()
            | true, livePaths ->
                pending.Remove commit.Hash |> ignore
                let parentCommits = parents commit
                let! files = readFiles commit
                let parentFiles = ResizeArray()
                for parent in parentCommits do
                    let! files = readFiles parent
                    parentFiles.Add files

                let changed = Trees.ChangedPaths livePaths files parentFiles
                mergeState resultMap changed commit

                // A path not present in a parent was created by this commit (relative to that parent), so the
                // parent's history doesn't belong to it. Deleted files are never live.
                // TODO: This is the place to track renames: map the path to its name in the parent instead.
                for parent, parentFiles in Seq.zip parentCommits parentFiles do
                    for path in livePaths do
                        if parentFiles.ContainsKey path then
                            match pending.TryGetValue parent.Hash with
                            | true, set -> set.Add path |> ignore
                            | false, _ -> pending.Add(parent.Hash, HashSet [| path |])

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
