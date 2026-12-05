// SPDX-FileCopyrightText: 2025-2026 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

open System
open System.CommandLine
open System.CommandLine.Invocation
open System.Reflection
open System.Threading
open System.Threading.Tasks
open DotNetAuthors
open Fenrir.Git
open TruePath

let private printVersion() =
    let version = Assembly.GetExecutingAssembly().GetName().Version |> nonNull
    printfn $"dotnet-authors v{version}"

let private printFilteredCommits filter: Task = task {
    let repository = Git.Repository AbsolutePath.CurrentWorkingDirectory
    let! headCommit = Refs.ReadHead repository.DotGit
    let! fileContributors = Git.GetCommitsPerFile repository (nonNull headCommit).CommitObjectId
    fileContributors
    |> Seq.sortBy _.Key.Value
    |> Seq.filter(fun kvp -> filter kvp.Key)
    |> Seq.iter(fun kvp ->
        let path = kvp.Key
        let commits = String.concat ", " (Seq.map string kvp.Value)
        printfn $"{path}: {commits}"
    )
}

let private printFilteredAuthors filter: Task = task {
    let repository = Git.Repository AbsolutePath.CurrentWorkingDirectory
    let! headCommit = Refs.ReadHead repository.DotGit
    let! fileAuthors = Git.GetAuthorsPerFile repository (nonNull headCommit).CommitObjectId
    fileAuthors
    |> Seq.sortBy _.Key.Value
    |> Seq.filter(fun kvp -> filter kvp.Key)
    |> Seq.iter(fun kvp ->
        let path = kvp.Key
        let authors = String.concat ", " (Seq.map string kvp.Value)
        printfn $"{path}: {authors}"
    )
}

let private repoRelativeFileExists(path: LocalPath) =
    (AbsolutePath.CurrentWorkingDirectory / path).ReadKind().HasValue

let private fileFilter(file: string | null): LocalPath -> bool =
    match file with
    | null -> repoRelativeFileExists
    | file ->
        let filePath = LocalPath file
        fun path -> path = filePath

let private fileCommand (name: string) (description: string) (print: (LocalPath -> bool) -> Task) =
    let fileArgument =
        Argument<string>(
            "file",
            Description = "Path to a file, relative to the repository root. If omitted, all files in the repository are processed.",
            Arity = ArgumentArity.ZeroOrOne
        )
    let command = Command(name, description)
    command.Add fileArgument
    command.SetAction(Func<ParseResult, CancellationToken, Task>(fun parseResult _ ->
        print(fileFilter(parseResult.GetValue fileArgument))
    ))
    command

type private PrintVersionAction() =
    inherit SynchronousCommandLineAction()
    override _.Invoke _ =
        printVersion()
        0

let private createRootCommand() =
    let root = RootCommand "Maintain copyright and author information in a repository. Always run the program from the repository root."
    root.Add(
        fileCommand
            "authors"
            "Print authors contributed to a file (or all files in repo by default)."
            printFilteredAuthors
    )
    root.Add(
        fileCommand
            "commits"
            "Print commits contributed to a file (or all files in repo by default)."
            printFilteredCommits
    )
    for option in root.Options do
        match option with
        | :? VersionOption as versionOption -> versionOption.Action <- PrintVersionAction()
        | _ -> ()
    root

[<EntryPoint>]
let main(args: string[]): int =
    createRootCommand().Parse(args).InvokeAsync().GetAwaiter().GetResult()
