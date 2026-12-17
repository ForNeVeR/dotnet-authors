namespace DotNetAuthors

open System
open System.Threading.Tasks
open TruePath
open TruePath.SystemIo
open YamlDotNet.Serialization
open YamlDotNet.Serialization.NamingConventions

/// Determines how the contributions are attributed to the group author (see <c>Config.DefaultAuthorGroup</c>) when
/// updating the REUSE metadata of the files.
type GroupingMode =
    /// The group author is not used: the contributors are written as they are. This is the default mode.
    | NoGrouping = 0
    /// The group author is introduced instead of the new lines that would otherwise be added into the author list.
    | GroupNewAuthors = 1
    /// The group author is introduced in case a new year has to be added to an existing author, or a new author has to
    /// be added.
    | GroupNewContributions = 2
    /// Same as <see cref="F:DotNetAuthors.GroupingMode.GroupNewContributions"/>, and also removes the existing entries
    /// of the authors who contribute in a new year, moving their years to the group author.
    | GroupChangedAuthors = 3
    /// The contribution info of all the files is rewritten to only include the group author.
    | GroupEverything = 4

// DTO for YAML deserialization
[<AllowNullLiteral>]
type ConfigDto() =
    member val DefaultAuthorGroup = null : string | null with get, set
    member val GroupingMode = GroupingMode.NoGrouping with get, set

type Config =
    {
        /// Group for all the authors in the repository, used according to the <see cref="GroupingMode"/>. Required
        /// unless the grouping mode is <see cref="F:DotNetAuthors.GroupingMode.NoGrouping"/>.
        DefaultAuthorGroup: string | null
        /// Determines how the contributions are attributed to the <see cref="DefaultAuthorGroup"/>.
        GroupingMode: GroupingMode
    }

    /// The configuration used when there is no configuration file.
    static member Default = {
        DefaultAuthorGroup = null
        GroupingMode = GroupingMode.NoGrouping
    }

    /// Reads the configuration from the file. Returns <see cref="Default"/> if the file doesn't exist or is empty.
    static member Read(path: AbsolutePath): Task<Config> = task {
        if not(path.ExistsFile()) then return Config.Default else

        let! text = path.ReadAllTextAsync()
        let deserializer =
            DeserializerBuilder()
                .WithNamingConvention(CamelCaseNamingConvention.Instance)
                .IgnoreUnmatchedProperties()
                .Build()

        match deserializer.Deserialize<ConfigDto>(text) with
        | null -> return Config.Default
        | parsed ->

        let mode = parsed.GroupingMode
        if not(Enum.IsDefined mode) then
            failwith $"groupingMode has an unknown value: {mode}."

        let group = parsed.DefaultAuthorGroup
        if mode <> GroupingMode.NoGrouping && String.IsNullOrWhiteSpace group then
            failwith $"defaultAuthorGroup is required when groupingMode is {mode}."

        return {
            DefaultAuthorGroup = group
            GroupingMode = mode
        }
    }
