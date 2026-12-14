// SPDX-FileCopyrightText: 2025 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

module internal DotNetAuthors.Trees

open System.Collections.Generic
open System.Threading.Tasks
open Fenrir.Git
open Fenrir.Git.Metadata
open TruePath

type CommitTree = {
    Commit: Commit
    Files: IReadOnlyDictionary<LocalPath, Sha1Hash>
}

let rec private AppendFilesFromSubTree(index: PackIndex,
                                       dotGit: LocalPath,
                                       tree: Sha1Hash,
                                       prefix: LocalPath option,
                                       result: Dictionary<_, _>): Task = task {
    let appendPathElement(x: string) = prefix |> Option.map(fun p -> p / x) |> Option.defaultWith(fun() -> LocalPath x)

    let! atoms = Trees.ReadTreeBody(index, dotGit, tree)
    for atom in atoms do
        let! header = Objects.ReadHeader(index, dotGit, atom.Hash)
        match header.Type with
        | GitObjectType.GitBlob -> result.Add(appendPathElement atom.Name, atom.Hash)
        | GitObjectType.GitTree -> do! AppendFilesFromSubTree(index, dotGit, atom.Hash, Some(appendPathElement atom.Name), result)
        | other -> failwithf $"Incorrect tree {tree}: atom {atom.Name} has kind {other}."
}

let ReadFull (index: PackIndex) (dotGit: LocalPath) (commit: Commit): Task<CommitTree> = task {
    let files = Dictionary()
    do! AppendFilesFromSubTree(index, dotGit, commit.Body.Tree, None, files)
    return {
        Commit = commit
        Files = files
    }
}

/// <summary>
/// Returns the paths from <paramref name="candidates"/> changed by a commit: the ones whose content in
/// <paramref name="files"/> differs from every parent (a path missing in a parent counts as different). For a root
/// commit (no parents), all the candidates are considered changed.
/// </summary>
/// <remarks>
/// A path whose content matches at least one parent is not considered changed: for a merge commit, it means the
/// content was taken from that parent's history.
/// </remarks>
/// <param name="candidates">The paths to check; all of them should be present in <paramref name="files"/>.</param>
/// <param name="files">The files of the commit.</param>
/// <param name="parentFiles">The files of each parent of the commit.</param>
let ChangedPaths (candidates: LocalPath seq)
                 (files: IReadOnlyDictionary<LocalPath, Sha1Hash>)
                 (parentFiles: IList<IReadOnlyDictionary<LocalPath, Sha1Hash>>): LocalPath seq =
    candidates
    |> Seq.filter(fun path ->
        let hash = files[path]
        parentFiles |> Seq.forall(fun parent ->
            match parent.TryGetValue path with
            | true, parentHash -> parentHash <> hash
            | false, _ -> true
        )
    )
