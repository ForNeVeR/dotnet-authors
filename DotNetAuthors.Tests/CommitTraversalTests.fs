// SPDX-FileCopyrightText: 2025-2026 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

namespace DotNetAuthors.Tests

open System
open System.Security.Cryptography
open System.Text
open System.Threading.Tasks
open DotNetAuthors
open DotNetAuthors.Commits
open DotNetAuthors.Tests.TestFramework
open Fenrir.Git
open Meziantou.Extensions.Logging.Xunit
open Microsoft.Extensions.Logging
open TruePath
open TruePath.SystemIo
open Xunit
open Xunit.Abstractions

type CommitTraversalTests(output: ITestOutputHelper) =

    let logger = XUnitLogger(output, LoggerExternalScopeProvider(), null)

    let CountCommitsUsingSystemClient repo = task {
        let! result = RunGit(repo, [|"log"; "--oneline"|])
        let lines = result.StandardOutput.Trim().Split '\n'
        return lines.Length
    }

    let WriteFile (repository: AbsolutePath) (name: string) (content: string) =
        (repository / name).WriteAllTextAsync content

    let DeleteFile (repository: AbsolutePath) (name: string) =
        (repository / name).Delete()

    let ContributorNamesPerFile(repository: AbsolutePath) = task {
        let! head = Refs.ReadHead(LocalPath repository / ".git")
        let! contributors = Git.GetContributorsPerFile (Git.Repository repository) (nonNull head).CommitObjectId None
        return
            contributors
            |> Seq.map(fun kvp -> kvp.Key.Value, kvp.Value |> Seq.map _.Name |> Seq.sort |> Seq.toArray)
            |> Seq.sortBy fst
            |> Seq.toArray
    }

    [<Fact>]
    member _.``Commit count should be correct``(): Task = task {
        let! testRepoBase = CloneTeamExplorerEverywhere()
        let! commits = Git.ReadCommits logger (Git.Repository testRepoBase)
        let! nativeCommits = CountCommitsUsingSystemClient testRepoBase
        Assert.True(nativeCommits > 0, $"Native commit count should be greater than zero but was {nativeCommits}.")
        Assert.Equal(nativeCommits, Seq.length commits)
    }

    [<Fact>]
    member _.``File contributing commits for single commit``(): Task = task {
        let! testRepoBase = CloneTeamExplorerEverywhere()
        let rootCommit = Sha1Hash.OfHexString "3751d9cd1ea573af7d37efcec5292cf36d8def98"
        let! contributingCommits = Git.GetCommitsPerFile (Git.Repository testRepoBase) rootCommit None
        Assert.Equal([| rootCommit |], contributingCommits[LocalPath "README.md"])
    }

    [<Fact>]
    member _.``File contributing commits for multiple commits``(): Task = task {
        let! testRepoBase = CloneTeamExplorerEverywhere()
        let rootCommit = Sha1Hash.OfHexString "3751d9cd1ea573af7d37efcec5292cf36d8def98"
        let secondCommit = Sha1Hash.OfHexString "367c1cd310239fc4c86786ec71d6281c152968cb"
        let! contributingCommits = Git.GetCommitsPerFile (Git.Repository testRepoBase) secondCommit None
        Assert.Equivalent([| rootCommit; secondCommit |], contributingCommits[LocalPath "README.md"])
        Assert.Equal([| secondCommit |], contributingCommits[LocalPath ".gitignore"])
        Assert.Equal([| secondCommit |], contributingCommits[LocalPath "build/.gitignore"])
    }

    [<Fact>]
    member _.``File contributing commits for a requested file set``(): Task = task {
        let! testRepoBase = CloneTeamExplorerEverywhere()
        let secondCommit = Sha1Hash.OfHexString "367c1cd310239fc4c86786ec71d6281c152968cb"
        let repository = Git.Repository testRepoBase
        let! allCommits = Git.GetCommitsPerFile repository secondCommit None
        let files = seq { LocalPath "README.md" }
        let! requestedCommits = Git.GetCommitsPerFile repository secondCommit (Some files)
        Assert.Equal<LocalPath>([| LocalPath "README.md" |], requestedCommits.Keys)
        Assert.Equal<Sha1Hash>(allCommits[LocalPath "README.md"], requestedCommits[LocalPath "README.md"])
    }

    [<Fact>]
    member _.``Requested files missing from the start commit are ignored``(): Task = task {
        let! repo = CreateEmptyRepository()
        do! WriteFile repo "a.txt" "a1"
        do! WriteFile repo "b.txt" "b1"
        do! CommitAllAs repo "Alice" "alice@example.com" 2020
        do! WriteFile repo "a.txt" "a2"
        do! WriteFile repo "b.txt" "b2"
        do! CommitAllAs repo "Bob" "bob@example.com" 2021

        let! head = Refs.ReadHead(LocalPath repo / ".git")
        let files = seq { LocalPath "a.txt"; LocalPath "missing.txt" }
        let! contributors = Git.GetContributorsPerFile (Git.Repository repo) (nonNull head).CommitObjectId (Some files)
        let result =
            contributors
            |> Seq.map(fun kvp -> kvp.Key.Value, kvp.Value |> Seq.map _.Name |> Seq.sort |> Seq.toArray)
            |> Seq.toArray
        Assert.Equal<string * string[]>([| "a.txt", [| "Alice"; "Bob" |] |], result)
    }

    [<Fact>]
    member _.``Contributors of deleted and recreated files are forgotten``(): Task = task {
        let! repo = CreateEmptyRepository()
        do! WriteFile repo "a.txt" "a1"
        do! WriteFile repo "b.txt" "b1"
        do! CommitAllAs repo "Alice" "alice@example.com" 2020
        DeleteFile repo "b.txt"
        do! CommitAllAs repo "Bob" "bob@example.com" 2021
        do! WriteFile repo "a.txt" "a2"
        do! CommitAllAs repo "Carol" "carol@example.com" 2022
        do! WriteFile repo "b.txt" "b2"
        do! CommitAllAs repo "Dave" "dave@example.com" 2023

        let! result = ContributorNamesPerFile repo
        Assert.Equal<string * string[]>(
            [|
                "a.txt", [| "Alice"; "Carol" |]
                "b.txt", [| "Dave" |]
            |],
            result
        )
    }

    [<Fact>]
    member _.``Merge commits without own changes are not credited``(): Task = task {
        let! repo = CreateEmptyRepository()
        do! WriteFile repo "a.txt" "a1"
        do! WriteFile repo "b.txt" "b1"
        do! CommitAllAs repo "Alice" "alice@example.com" 2020
        let! _ = RunGit(repo, [| "checkout"; "-b"; "feature" |])
        do! WriteFile repo "a.txt" "a2"
        do! CommitAllAs repo "Bob" "bob@example.com" 2021
        let! _ = RunGit(repo, [| "checkout"; "main" |])
        do! WriteFile repo "b.txt" "b2"
        do! CommitAllAs repo "Carol" "carol@example.com" 2022
        do! RunGitAs repo "Dave" "dave@example.com" [| "merge"; "--no-ff"; "--message"; "Merge"; "feature" |]

        let! result = ContributorNamesPerFile repo
        Assert.Equal<string * string[]>(
            [|
                "a.txt", [| "Alice"; "Bob" |]
                "b.txt", [| "Alice"; "Carol" |]
            |],
            result
        )
    }

    [<Fact>]
    member _.``Merge base is processed after all the merged branches``(): Task = task {
        // The history of each file only reaches the merge base via one of the branches.
        let! repo = CreateEmptyRepository()
        do! WriteFile repo "b.txt" "b1"
        do! WriteFile repo "c.txt" "c1"
        do! CommitAllAs repo "Alice" "alice@example.com" 2020
        let! _ = RunGit(repo, [| "checkout"; "-b"; "feature" |])
        DeleteFile repo "b.txt"
        do! CommitAllAs repo "Bob" "bob@example.com" 2021
        let! _ = RunGit(repo, [| "checkout"; "main" |])
        DeleteFile repo "c.txt"
        do! CommitAllAs repo "Carol" "carol@example.com" 2022
        do! RunGitAs repo "Dave" "dave@example.com" [| "merge"; "--no-commit"; "--strategy=ours"; "feature" |]
        do! WriteFile repo "c.txt" "c1"
        do! CommitAllAs repo "Dave" "dave@example.com" 2023

        let! result = ContributorNamesPerFile repo
        Assert.Equal<string * string[]>(
            [|
                "b.txt", [| "Alice" |]
                "c.txt", [| "Alice" |]
            |],
            result
        )
    }

    [<Fact>]
    member _.``Authors contributing commits``(): Task = task {
        let sha256(s: string | null) =
            match s with
            | null -> ""
            | s ->

            use sha256 = SHA256.Create()
            let bytes = Encoding.UTF8.GetBytes(s)
            let hash = sha256.ComputeHash(bytes)
            Convert.ToHexString hash

        let! testRepoBase = CloneTeamExplorerEverywhere()
        let secondCommit = Sha1Hash.OfHexString "367c1cd310239fc4c86786ec71d6281c152968cb"
        let! contributingCommits = Git.GetContributorsPerFile (Git.Repository testRepoBase) secondCommit None
        let assertContribution1(a: GitContribution) = // compare hashes to not expose other people's emails in our code
            Assert.Equal(DateTimeOffset.FromUnixTimeSeconds 1457121723, a.Date)
            Assert.Equal(TimeSpan.FromHours(-5), a.Date.Offset)
            Assert.Equal("David Staheli", a.Name)
            Assert.Equal("91B948ADED5F83812F6F2308F44E15CE41A12786F16FFE37C66524AF3C7D1D53", sha256 a.Email)
        let assertContribution2(a: GitContribution) =
            Assert.Equal(DateTimeOffset.FromUnixTimeSeconds 1455909603, a.Date)
            Assert.Equal(TimeSpan.FromHours(-8), a.Date.Offset)
            Assert.Equal("Microsoft GitHub User", a.Name)
            Assert.Equal("87E5C9B285C4C2EF84DAE798C1D05709106E01715D080F90D9FC19AA313D6E92", sha256 a.Email)

        Assert.Collection<GitContribution>(
            contributingCommits[LocalPath "README.md"] |> Seq.sortBy _.Email,
            assertContribution1,
            assertContribution2
        )
        assertContribution1(contributingCommits[LocalPath ".gitignore"] |> Seq.exactlyOne)
        assertContribution1(contributingCommits[LocalPath "build/.gitignore"] |> Seq.exactlyOne)
    }
