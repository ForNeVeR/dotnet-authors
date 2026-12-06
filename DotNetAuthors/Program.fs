// SPDX-FileCopyrightText: 2025-2026 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

open System
open System.CommandLine
open System.CommandLine.Invocation
open System.IO
open System.Reflection
open System.Text.Json
open System.Threading
open System.Threading.Tasks
open DotNetAuthors
open Fenrir.Git
open TruePath

module private ExitCodes =
    let Success = 0
    let UnexpectedError = 1
    let InvalidArguments = 2
    let VerificationFailed = 3
    let VerificationError = 4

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

let private collectGitAuthors filter includeFiles: Task<Json.AuthorsGroup> = task {
    let repository = Git.Repository AbsolutePath.CurrentWorkingDirectory
    let! headCommit = Refs.ReadHead repository.DotGit
    let! fileContributors = Git.GetContributorsPerFile repository (nonNull headCommit).CommitObjectId
    let records =
        fileContributors
        |> Seq.filter(fun kvp -> filter kvp.Key)
        |> Seq.collect(fun kvp ->
            kvp.Value
            |> Seq.map(fun contribution -> {
                Authors.Authorship.Name = contribution.Name
                Authors.Authorship.Contact = contribution.Email
                Authors.Authorship.Years = Seq.empty
                Authors.Authorship.File = kvp.Key
            })
        )
    return Authors.Aggregate false includeFiles records
}

let private collectReuseAuthors filter includeFiles: Task<Json.AuthorsGroup> =
    Reuse.CollectAuthors AbsolutePath.CurrentWorkingDirectory filter includeFiles

let private writeAuthors (output: TextWriter) (authors: Json.AuthorsGroup): Task =
    output.WriteLineAsync(Json.Serialize authors)

let private withOutput (path: string | null) (write: TextWriter -> Task): Task = task {
    match path with
    | null -> do! write Console.Out
    | path ->
        use writer = File.CreateText path
        do! write writer
}

let private formatDifference(difference: Authors.AuthorDifference): string =
    match difference with
    | Authors.Missing name -> $"missing: {name}"
    | Authors.Unexpected name -> $"unexpected: {name}"
    | Authors.Changed name -> $"changed: {name}"
    | Authors.Duplicate name -> $"duplicate: {name}"

let private verifyAuthors (path: string) (expected: Json.AuthorsGroup): Task<int> = task {
    let! actual = task {
        try
            let! json = File.ReadAllTextAsync path
            match Json.Deserialize<Json.AuthorsGroup> json with
            | null -> return Error "the file contains no author data"
            | actual when isNull(box actual.Authors) -> return Error "the file contains no author list"
            | actual when actual.Authors |> Array.exists(fun author -> isNull(box author) || isNull(box author.Name)) ->
                return Error "the file contains an author entry without a name"
            | actual -> return Ok actual
        with
        | :? IOException
        | :? UnauthorizedAccessException
        | :? JsonException
        | :? ArgumentException
        | :? NotSupportedException as ex -> return Error ex.Message
    }
    match actual with
    | Error message ->
        eprintfn $"Cannot verify file {path}: {message}"
        return ExitCodes.VerificationError
    | Ok actual ->
        let differences = Authors.Compare expected actual
        if differences.Length = 0 then
            return ExitCodes.Success
        else
            eprintfn $"File {path} does not match the current data:"
            for difference in differences do
                eprintfn $"  {formatDifference difference}"
            eprintfn "Run the command without --verify to update it."
            return ExitCodes.VerificationFailed
}

let private repoRelativeFileExists(path: LocalPath) =
    (AbsolutePath.CurrentWorkingDirectory / path).ReadKind().HasValue

let private fileFilter(file: string | null): LocalPath -> bool =
    match file with
    | null -> repoRelativeFileExists
    | file ->
        let filePath = LocalPath file
        fun path -> path = filePath

let private createFileArgument() =
    Argument<string>(
        "file",
        Description = "Path to a file, relative to the repository root. If omitted, all files in the repository are processed.",
        Arity = ArgumentArity.ZeroOrOne
    )

let private fileCommand (name: string) (description: string) (print: (LocalPath -> bool) -> Task) =
    let fileArgument = createFileArgument()
    let command = Command(name, description)
    command.Add fileArgument
    command.SetAction(Func<ParseResult, CancellationToken, Task>(fun parseResult _ ->
        print(fileFilter(parseResult.GetValue fileArgument))
    ))
    command

/// Adds the authors options and action to the command. Creates new symbols on every call, since the same configuration
/// is applied to both the root command (as the default one) and the explicit authors command.
let private configureAuthors(command: Command): unit =
    let sourceOption =
        Option<string>(
            "--source",
            Description = "Source of the author information: git (commit authors) or reuse (copyright holders from the REUSE metadata).",
            Required = true
        )
    sourceOption.AcceptOnlyFromAmong("git", "reuse") |> ignore
    let formatOption =
        Option<string>(
            "--format",
            Description = "Output format. Only json is supported for now.",
            Required = true
        )
    formatOption.AcceptOnlyFromAmong "json" |> ignore
    let outputOption =
        Option<string>(
            "--output",
            Description = "Path to the file to write the output to. If omitted, the output is printed to the standard output."
        )
    let verifyOption =
        Option<bool>(
            "--verify",
            Description = "Instead of writing the output file, check that it matches the current data. Requires --output. Exits with code 3 if the file doesn't match, and 4 if it can't be read.",
            DefaultValueFactory = (fun _ -> false)
        )
    let includeFilesOption =
        Option<bool>(
            "--include-files",
            Description = "Include the list of files authored by each author.",
            DefaultValueFactory = (fun _ -> false)
        )
    let fileArgument = createFileArgument()

    command.Add sourceOption
    command.Add formatOption
    command.Add outputOption
    command.Add verifyOption
    command.Add includeFilesOption
    command.Add fileArgument
    outputOption.Validators.Add(fun result ->
        if String.IsNullOrWhiteSpace(result.GetValueOrDefault<string>()) then
            result.AddError "The --output option requires a file path."
    )
    verifyOption.Validators.Add(fun result ->
        if result.GetValueOrDefault<bool>() && isNull(result.GetResult outputOption) then
            result.AddError "The --verify option requires --output."
    )
    command.SetAction(Func<ParseResult, CancellationToken, Task<int>>(fun parseResult _ -> task {
        let file = parseResult.GetValue fileArgument
        let includeFiles = parseResult.GetRequiredValue includeFilesOption
        let outputPath = parseResult.GetValue outputOption
        let! authors =
            match parseResult.GetValue sourceOption with
            | "git" -> collectGitAuthors (fileFilter file) includeFiles
            | "reuse" ->
                let filter =
                    match file with
                    | null -> fun _ -> true
                    | file ->
                        let filePath = LocalPath file
                        fun path -> path = filePath
                collectReuseAuthors filter includeFiles
            | other -> failwith $"Unsupported source: {other}."
        if parseResult.GetRequiredValue verifyOption then
            return! verifyAuthors (nonNull outputPath) authors
        else
            do! withOutput outputPath (fun output -> writeAuthors output authors)
            return ExitCodes.Success
    }))

let private writeAuthorMetadata(): Task = task {
    let! configuration = Config.Read(AbsolutePath.CurrentWorkingDirectory / "dotnet-authors.yml")
    let repository = Git.Repository AbsolutePath.CurrentWorkingDirectory
    do! Commands.WriteAuthorMetadata(configuration, repository)
}

type private PrintVersionAction() =
    inherit SynchronousCommandLineAction()
    // The root command has required options (see configureAuthors), which shouldn't prevent printing the version.
    override _.ClearsParseErrors = true
    override _.Invoke _ =
        printVersion()
        0

let private createRootCommand() =
    let root = RootCommand "Maintain copyright and author information in a repository. Always run the program from the repository root. If no command is specified, authors is assumed."
    configureAuthors root
    let authors = Command("authors", "Print authors contributed to a file (or all files in repo by default). This is the default command.")
    configureAuthors authors
    root.Add authors
    root.Add(
        fileCommand
            "commits"
            "Print commits contributed to a file (or all files in repo by default)."
            printFilteredCommits
    )
    let authorsToMetadata =
        Command(
            "authors-to-metadata",
            "For all the files in the repository, process the authors according to the configuration file \"./dotnet-authors.yml\" and write them to REUSE metadata of each file."
        )
    authorsToMetadata.SetAction(Func<ParseResult, CancellationToken, Task>(fun _ _ -> writeAuthorMetadata()))
    root.Add authorsToMetadata
    for option in root.Options do
        match option with
        | :? VersionOption as versionOption -> versionOption.Action <- PrintVersionAction()
        | _ -> ()
    root

[<EntryPoint>]
let main(args: string[]): int =
    let parseResult = createRootCommand().Parse args
    let configuration = InvocationConfiguration(EnableDefaultExceptionHandler = false)
    try
        let exitCode = parseResult.InvokeAsync(configuration).GetAwaiter().GetResult()
        match parseResult.Action with
        // The parse error exit code isn't configurable, so override it here.
        | :? ParseErrorAction -> ExitCodes.InvalidArguments
        | _ -> exitCode
    with ex ->
        eprintfn $"Unhandled exception: {ex}"
        ExitCodes.UnexpectedError
