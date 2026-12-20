module DotNetAuthors.Tests.CommandTests

open System
open System.Collections.Generic
open System.Collections.Immutable
open System.Threading.Tasks
open DotNetAuthors
open DotNetAuthors.Commands
open DotNetAuthors.Commits
open FVNever.Reuse
open TruePath
open Xunit

let private Contribution name email year =
    { Name = name; Email = email; Date = DateTimeOffset(year, 1, 1, 0, 0, 0, TimeSpan.Zero) }

[<Fact>]
let ``UpdateCopyrightStatements should generate a new entry``(): unit =
    let existing = Array.empty
    let contributors = [|
        Contribution "John" "john@example.com" 2020
    |]
    let expected = [|
        CopyrightNotice.Parse "2020 John <john@example.com>"
    |]
    Assert.Equal<CopyrightNotice>(expected, UpdateCopyrightStatements Config.Default existing contributors)

[<Fact>]
let ``UpdateCopyrightStatements should update the entry year``(): unit =
    let existing = [|
        CopyrightNotice.Parse "2020 John <john@example.com>"
    |]
    let contributors = [|
        Contribution "John" "john@example.com" 2021
    |]
    let expected = [|
        CopyrightNotice.Parse "2020-2021 John <john@example.com>"
    |]
    Assert.Equal<CopyrightNotice>(expected, UpdateCopyrightStatements Config.Default existing contributors)

let private GroupAuthor = "Example contributors <https://example.com>"
let private GroupConfig mode = { DefaultAuthorGroup = GroupAuthor; GroupingMode = mode }

[<Fact>]
let ``UpdateCopyrightStatements should replace an entry with a group entry``(): unit =
    let existing = [|
        CopyrightNotice.Parse "2020 John <john@example.com>"
    |]
    let contributors = [|
        Contribution "John" "john@example.com" 2021
    |]
    let expected = [|
        CopyrightNotice.Parse $"2020-2021 {GroupAuthor}"
    |]
    Assert.Equal<CopyrightNotice>(
        expected,
        UpdateCopyrightStatements (GroupConfig GroupingMode.GroupEverything) existing contributors
    )

[<Fact>]
let ``UpdateCopyrightStatements with GroupEverything replaces all the entries with a group entry``(): unit =
    let existing = [|
        CopyrightNotice.Parse "Somebody Else"
        CopyrightNotice.Parse "2018 Zed <z@example.com>"
        CopyrightNotice.Parse "2020 John <john@example.com>"
    |]
    let contributors = [|
        Contribution "John" "john@example.com" 2021
        Contribution "Jane" "jane@example.com" 2022
    |]
    let expected = [|
        CopyrightNotice.Parse $"2018-2022 {GroupAuthor}"
    |]
    Assert.Equal<CopyrightNotice>(
        expected,
        UpdateCopyrightStatements (GroupConfig GroupingMode.GroupEverything) existing contributors
    )

[<Fact>]
let ``UpdateCopyrightStatements with GroupEverything does not replace a covering group entry``(): unit =
    let existing = [|
        CopyrightNotice.Parse $"2018-2022 {GroupAuthor}"
    |]
    let contributors = [|
        Contribution "John" "john@example.com" 2021
    |]
    Assert.Empty(UpdateCopyrightStatements (GroupConfig GroupingMode.GroupEverything) existing contributors)

[<Fact>]
let ``UpdateCopyrightStatements with GroupNewAuthors adds new authors to the group entry``(): unit =
    let existing = [|
        CopyrightNotice.Parse "2020 John <john@example.com>"
    |]
    let contributors = [|
        Contribution "John" "john@example.com" 2021
        Contribution "Jane" "jane@example.com" 2022
    |]
    let expected = [|
        CopyrightNotice.Parse "2020-2021 John <john@example.com>"
        CopyrightNotice.Parse $"2022 {GroupAuthor}"
    |]
    Assert.Equal<CopyrightNotice>(
        expected,
        UpdateCopyrightStatements (GroupConfig GroupingMode.GroupNewAuthors) existing contributors
    )

[<Fact>]
let ``UpdateCopyrightStatements with GroupNewAuthors extends the existing group entry``(): unit =
    let existing = [|
        CopyrightNotice.Parse $"2019 {GroupAuthor}"
        CopyrightNotice.Parse "2020 John <john@example.com>"
    |]
    let contributors = [|
        Contribution "John" "john@example.com" 2020
        Contribution "Jane" "jane@example.com" 2022
    |]
    let expected = [|
        CopyrightNotice.Parse $"2019-2022 {GroupAuthor}"
        CopyrightNotice.Parse "2020 John <john@example.com>"
    |]
    Assert.Equal<CopyrightNotice>(
        expected,
        UpdateCopyrightStatements (GroupConfig GroupingMode.GroupNewAuthors) existing contributors
    )

[<Fact>]
let ``UpdateCopyrightStatements with GroupNewContributions adds new years to the group entry``(): unit =
    let existing = [|
        CopyrightNotice.Parse "2020 John <john@example.com>"
    |]
    let contributors = [|
        Contribution "John" "john@example.com" 2020
        Contribution "John" "john@example.com" 2021
        Contribution "Jane" "jane@example.com" 2022
    |]
    let expected = [|
        CopyrightNotice.Parse "2020 John <john@example.com>"
        CopyrightNotice.Parse $"2021-2022 {GroupAuthor}"
    |]
    Assert.Equal<CopyrightNotice>(
        expected,
        UpdateCopyrightStatements (GroupConfig GroupingMode.GroupNewContributions) existing contributors
    )

[<Fact>]
let ``UpdateCopyrightStatements with GroupNewContributions does not change years covered by the group entry``(): unit =
    let existing = [|
        CopyrightNotice.Parse "2020 John <john@example.com>"
        CopyrightNotice.Parse $"2020-2022 {GroupAuthor}"
    |]
    let contributors = [|
        Contribution "John" "john@example.com" 2021
        Contribution "Jane" "jane@example.com" 2022
    |]
    Assert.Empty(UpdateCopyrightStatements (GroupConfig GroupingMode.GroupNewContributions) existing contributors)

[<Fact>]
let ``UpdateCopyrightStatements with GroupChangedAuthors moves the changed authors to the group entry``(): unit =
    let existing = [|
        CopyrightNotice.Parse "2018 Zed <z@example.com>"
        CopyrightNotice.Parse "2020 John <john@example.com>"
    |]
    let contributors = [|
        Contribution "John" "john@example.com" 2021
        Contribution "Jane" "jane@example.com" 2022
    |]
    let expected = [|
        CopyrightNotice.Parse "2018 Zed <z@example.com>"
        CopyrightNotice.Parse $"2020-2022 {GroupAuthor}"
    |]
    Assert.Equal<CopyrightNotice>(
        expected,
        UpdateCopyrightStatements (GroupConfig GroupingMode.GroupChangedAuthors) existing contributors
    )

[<Fact>]
let ``UpdateCopyrightStatements with GroupChangedAuthors keeps the unchanged authors``(): unit =
    let existing = [|
        CopyrightNotice.Parse "2020-2021 John <john@example.com>"
    |]
    let contributors = [|
        Contribution "John" "john@example.com" 2021
    |]
    Assert.Empty(UpdateCopyrightStatements (GroupConfig GroupingMode.GroupChangedAuthors) existing contributors)

[<Fact>]
let ``UpdateCopyrightStatements fails without a group author for a grouping mode``(): unit =
    let config = { DefaultAuthorGroup = null; GroupingMode = GroupingMode.GroupNewAuthors }
    let ex = Assert.ThrowsAny<exn>(fun () -> UpdateCopyrightStatements config Array.empty Array.empty |> ignore)
    Assert.Contains("defaultAuthorGroup is required when groupingMode is GroupNewAuthors", ex.Message)

[<Fact>]
let ``UpdateCopyrightStatements should not replace an identical entry``(): unit =
    let existing = [|
        CopyrightNotice.Parse "2020 John <john@example.com>"
    |]
    let contributors = [|
        Contribution "John" "john@example.com" 2020
    |]
    Assert.Empty(UpdateCopyrightStatements Config.Default existing contributors)

[<Fact>]
let ``UpdateCopyrightStatements should not replace a contained entry``(): unit =
    let existing = [|
        CopyrightNotice.Parse "2020, 2026 John <john@example.com>"
    |]
    let contributors = [|
        Contribution "John" "john@example.com" 2026
    |]
    Assert.Empty(UpdateCopyrightStatements Config.Default existing contributors)

[<Fact>]
let ``UpdateCopyrightStatements orders notices by first contribution date``(): unit =
    let existing = [|
        CopyrightNotice.Parse "2020 Zed <z@example.com>"
        CopyrightNotice.Parse "2021 Bob <b@example.com>"
        CopyrightNotice.Parse "2019 Alice <a@example.com>"
    |]
    let contributors = [|
        Contribution "Bob" "b@example.com" 2022
        Contribution "Alice" "a@example.com" 2023
        Contribution "Carol" "c@example.com" 2021
    |]
    let expected = [|
        CopyrightNotice.Parse "2019-2023 Alice <a@example.com>"
        CopyrightNotice.Parse "2020 Zed <z@example.com>"
        CopyrightNotice.Parse "2021 Carol <c@example.com>"
        CopyrightNotice.Parse "2021-2022 Bob <b@example.com>"
    |]
    Assert.Equal<CopyrightNotice>(expected, UpdateCopyrightStatements Config.Default existing contributors)

[<Fact>]
let ``WriteAuthorMetadata works correctly``(): Task = task {
    let configuration = {
        DefaultAuthorGroup = "LogList contributors <https://github.com/codingteam/loglist>"
        GroupingMode = GroupingMode.GroupEverything
    }

    let! repo = TestFramework.CloneLogList()

    let repository = Git.Repository repo
    do! WriteAuthorMetadata(configuration, repository, None)

    let! data = ReuseDirectory.ReadEntries repo
    let readMePath = repo / "README.md"
    let readMeFileData = data |> Seq.filter(fun x -> x.Path = readMePath) |> Seq.exactlyOne
    Assert.Equal(
        ReuseFileEntry(
            readMePath,
            ImmutableArray.Create(),
            ImmutableArray.Create(
                CopyrightNotice.Parse "2014-2025 LogList contributors <https://github.com/codingteam/loglist>"
            )
        ), readMeFileData
    )
}

[<Fact>]
let ``WriteAuthorMetadata only updates the requested files``(): Task = task {
    let configuration = {
        DefaultAuthorGroup = "LogList contributors <https://github.com/codingteam/loglist>"
        GroupingMode = GroupingMode.GroupEverything
    }

    let! repo = TestFramework.CloneLogList()
    let readMePath = repo / "README.md"
    let otherEntries() = task {
        let! data = ReuseDirectory.ReadEntries repo
        return data |> Seq.filter(fun x -> x.Path <> readMePath) |> Seq.sortBy _.Path.Value |> Seq.toArray
    }
    let! entriesBefore = otherEntries()

    let repository = Git.Repository repo
    let files = seq { LocalPath "README.md" }
    do! WriteAuthorMetadata(configuration, repository, Some files)

    let! data = ReuseDirectory.ReadEntries repo
    let readMeFileData = data |> Seq.filter(fun x -> x.Path = readMePath) |> Seq.exactlyOne
    Assert.Equal(
        ReuseFileEntry(
            readMePath,
            ImmutableArray.Create(),
            ImmutableArray.Create(
                CopyrightNotice.Parse "2014-2025 LogList contributors <https://github.com/codingteam/loglist>"
            )
        ), readMeFileData
    )

    let! entriesAfter = otherEntries()
    Assert.Equal<ReuseFileEntry>(entriesBefore, entriesAfter)

    let! remainingPatch = ComputeMetadataPatch(configuration, repository, None)
    Assert.NotEmpty remainingPatch
    Assert.DoesNotContain(remainingPatch, fun x -> x.Path = readMePath)
}

[<Fact>]
let ``PatchMetadata provides a correct patch``(): unit =
    let path x = AbsolutePath.CurrentWorkingDirectory / x
    let originalData = [|
        ReuseFileEntry(
            path "1",
            ImmutableArray.Create("MIT", "Apache-2.0"),
            ImmutableArray.Create(CopyrightNotice.Parse "2021-2025 Test <test@example.com>")
        )
        ReuseFileEntry(
            path "2",
            ImmutableArray.Create("MIT"),
            ImmutableArray.Create(
                CopyrightNotice.Parse "2021 Test <test@example.com>",
                CopyrightNotice.Parse "2025 Test <test@example.com>"
            )
        )
        ReuseFileEntry(
            path "3",
            ImmutableArray.Create("MIT"),
            ImmutableArray.Create(
                CopyrightNotice.Parse "2021 Test <test@example.com>",
                CopyrightNotice.Parse "2025 Test <test@example.com>"
            )
        )
    |]
    let authorData = Dictionary [|
        let year x = DateTimeOffset(x, 1, 1, 0, 0, 0, TimeSpan.Zero)
        let entry p y =
            KeyValuePair(
                path p,
                HashSet([|{ Date = year y; Name = "Test"; Email = "test@example.com" }|])
            )
        entry "1" 2025
        entry "2" 2023
        entry "4" 2023
    |]
    let expectedResult = [|
        ReuseFileEntry(
            path "2",
            ImmutableArray.Create("MIT"),
            ImmutableArray.Create(CopyrightNotice.Parse "2021-2025 Test <test@example.com>")
        )
        ReuseFileEntry(
            path "4",
            ImmutableArray.Create(),
            ImmutableArray.Create(CopyrightNotice.Parse "2023 Test <test@example.com>")
        )
    |]

    Assert.Equal(expectedResult, PatchMetadata Config.Default originalData authorData |> Seq.sortBy _.Path.Value)
