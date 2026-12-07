using System.Runtime.InteropServices;

// The source-generated COM interop (GeneratedComInterface) can't marshal the VARIANT arguments that
// ITaskService.Connect and ITaskFolder.RegisterTaskDefinition take, so these use classic ComImport.
#pragma warning disable SYSLIB1096

namespace DisplayFollow.Platform;

// The Task Scheduler 2.0 COM interfaces (taskschd.h / taskschd.idl), declared with only what StartupManager uses.
//
// COM calls a member by its position in the vtable, so each interface declares every member up to the last one
// used, in the same order as the header, even when DisplayFollow never calls the ones in between. A property is a
// getter followed by a setter, so it takes two slots. These interfaces are IDispatch-based, which accounts for
// the first seven slots. COM interop doesn't flatten inheritance, so ILogonTrigger and IExecAction repeat the
// members of ITrigger and IAction.
//
// bool maps to VARIANT_BOOL and string to BSTR, which is the COM interop default and what these interfaces use.
// Constants such as the trigger and logon types are passed as plain ints.

[ComImport, Guid("2FABA4C7-4DA9-4013-9697-20CC3FD40F85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface ITaskService
{
    ITaskFolder GetFolder(string path);

    [return: MarshalAs(UnmanagedType.Interface)]
    object GetRunningTasks(int flags);

    ITaskDefinition NewTask(int flags);

    void Connect(object? serverName, object? user, object? domain, object? password);
}

[ComImport, Guid("8CFAC062-A080-4C15-9A88-AA7C2AF80DFC"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface ITaskFolder
{
    string Name { get; }

    string Path { get; }

    ITaskFolder GetFolder(string path);

    [return: MarshalAs(UnmanagedType.Interface)]
    object GetFolders(int flags);

    ITaskFolder CreateFolder(string subFolderName, object? sddl);

    void DeleteFolder(string subFolderName, int flags);

    /// <summary>
    /// Returns the HRESULT instead of throwing, so a task that doesn't exist (0x80070002, file not found)
    /// can be answered without raising an exception.
    /// </summary>
    [PreserveSig]
    int GetTask(string path, out IRegisteredTask task);

    [return: MarshalAs(UnmanagedType.Interface)]
    object GetTasks(int flags);

    void DeleteTask(string name, int flags);

    IRegisteredTask RegisterTask(string path, string xmlText, int flags, object? userId, object? password, int logonType, object? sddl);

    IRegisteredTask RegisterTaskDefinition(string path, ITaskDefinition definition, int flags, object? userId, object? password, int logonType, object? sddl);
}

/// <summary>Only ever received from the scheduler and ignored, so it needs no members.</summary>
[ComImport, Guid("9C86F320-DEE3-4DD1-B972-A303F26B061E"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface IRegisteredTask
{
}

[ComImport, Guid("F5BC8FC5-536D-4F77-B852-FBC1356FDEB6"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface ITaskDefinition
{
    IRegistrationInfo RegistrationInfo { get; set; }

    ITriggerCollection Triggers { get; set; }

    ITaskSettings Settings { get; set; }

    string Data { get; set; }

    IPrincipal Principal { get; set; }

    IActionCollection Actions { get; set; }
}

[ComImport, Guid("416D8B73-CB41-4EA1-805C-9BE9A5AC4A74"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface IRegistrationInfo
{
    string Description { get; set; }
}

[ComImport, Guid("D98D51E5-C9B4-496A-A9C1-18980261CF0F"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface IPrincipal
{
    string Id { get; set; }

    string DisplayName { get; set; }

    string UserId { get; set; }

    int LogonType { get; set; }

    string GroupId { get; set; }

    int RunLevel { get; set; }
}

[ComImport, Guid("8FD4711D-2D02-4C8C-87E3-EFF699DE127E"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface ITaskSettings
{
    bool AllowDemandStart { get; set; }

    string RestartInterval { get; set; }

    int RestartCount { get; set; }

    int MultipleInstances { get; set; }

    bool StopIfGoingOnBatteries { get; set; }

    bool DisallowStartIfOnBatteries { get; set; }

    bool AllowHardTerminate { get; set; }

    bool StartWhenAvailable { get; set; }

    string XmlText { get; set; }

    bool RunOnlyIfNetworkAvailable { get; set; }

    string ExecutionTimeLimit { get; set; }

    bool Enabled { get; set; }

    string DeleteExpiredTaskAfter { get; set; }

    int Priority { get; set; }
}

[ComImport, Guid("85DF5081-1B24-4F32-878A-D9D14DF4CB77"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface ITriggerCollection
{
    int Count { get; }

    [return: MarshalAs(UnmanagedType.Interface)]
    object Item(int index);

    [return: MarshalAs(UnmanagedType.IUnknown)]
    object NewEnum();

    ITrigger Create(int type);
}

/// <summary>Only used as the type <see cref="ITriggerCollection.Create"/> returns, then cast to the specific trigger.</summary>
[ComImport, Guid("09941815-EA89-4B5B-89E0-2A773801FAC3"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface ITrigger
{
}

[ComImport, Guid("72DADE38-FAE4-4B3E-BAF4-5D009AF02B1C"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface ILogonTrigger
{
    // The ITrigger members.
    int Type { get; }

    string Id { get; set; }

    object Repetition { get; set; } // an IRepetitionPattern, which DisplayFollow doesn't use

    string ExecutionTimeLimit { get; set; }

    string StartBoundary { get; set; }

    string EndBoundary { get; set; }

    bool Enabled { get; set; }

    // The ILogonTrigger members.
    string Delay { get; set; }

    string UserId { get; set; }
}

[ComImport, Guid("02820E19-7B98-4ED2-B2E8-FDCCCEFF619B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface IActionCollection
{
    int Count { get; }

    [return: MarshalAs(UnmanagedType.Interface)]
    object Item(int index);

    [return: MarshalAs(UnmanagedType.IUnknown)]
    object NewEnum();

    string XmlText { get; set; }

    IAction Create(int type);
}

/// <summary>Only used as the type <see cref="IActionCollection.Create"/> returns, then cast to the specific action.</summary>
[ComImport, Guid("BAE54997-48B1-4CBE-9965-D6BE263EBEA4"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface IAction
{
}

[ComImport, Guid("4C3D624D-FD6B-49A3-B9B7-09CB3CD3F047"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface IExecAction
{
    // The IAction members.
    string Id { get; set; }

    int Type { get; }

    // The IExecAction members.
    string Path { get; set; }

    string Arguments { get; set; }

    string WorkingDirectory { get; set; }
}
