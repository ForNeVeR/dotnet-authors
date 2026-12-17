// SPDX-FileCopyrightText: 2025 Friedrich von Never <friedrich@fornever.me>
//
// SPDX-License-Identifier: MIT

module DotNetAuthors.Tests.ConfigTests

open System
open System.Threading.Tasks
open DotNetAuthors
open TruePath
open TruePath.SystemIo
open Xunit

[<Fact>]
let ``Config.Read reads defaultAuthorGroup from YAML successfully``(): Task = task {
    let file = Temporary.CreateTempFile()
    let yaml = """
# Example configuration for dotnet-authors
# Expectation: the key name is camelCase in YAML
defaultAuthorGroup: "Example contributors <https://example.com/project>"
"""
    do! file.WriteAllTextAsync yaml
    let! config = Config.Read file
    Assert.Equal("Example contributors <https://example.com/project>", config.DefaultAuthorGroup)
    Assert.Equal(GroupingMode.NoGrouping, config.GroupingMode)
}

[<Fact>]
let ``Config.Read parses groupingMode``(): Task = task {
    let file = Temporary.CreateTempFile()
    let yaml = """
defaultAuthorGroup: "Example contributors <https://example.com/project>"
groupingMode: GroupNewContributions
"""
    do! file.WriteAllTextAsync yaml
    let! config = Config.Read file
    Assert.Equal({
        DefaultAuthorGroup = "Example contributors <https://example.com/project>"
        GroupingMode = GroupingMode.GroupNewContributions
    }, config)
}

[<Fact>]
let ``Config.Read fails when defaultAuthorGroup is missing for a grouping mode``(): Task = task {
    let file = Temporary.CreateTempFile()
    let yaml = """
# Invalid configuration: the grouping mode requires the author group
groupingMode: GroupEverything
"""
    do! file.WriteAllTextAsync yaml
    let! ex = Assert.ThrowsAsync(fun () -> Config.Read file)
    Assert.Contains("defaultAuthorGroup is required when groupingMode is GroupEverything", ex.Message)
}

[<Fact>]
let ``Config.Read defaults to NoGrouping without defaultAuthorGroup``(): Task = task {
    let file = Temporary.CreateTempFile()
    let yaml = """
someOtherField: "value"
"""
    do! file.WriteAllTextAsync yaml
    let! config = Config.Read file
    Assert.Equal(Config.Default, config)
}

[<Fact>]
let ``Config.Read returns the default configuration when the file is missing``(): Task = task {
    let file = Temporary.SystemTempDirectory() / $"{Guid.NewGuid()}.yml"
    let! config = Config.Read file
    Assert.Equal({ DefaultAuthorGroup = null; GroupingMode = GroupingMode.NoGrouping }, config)
}
