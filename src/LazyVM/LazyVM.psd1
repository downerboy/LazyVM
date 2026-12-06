@{
    RootModule           = 'LazyVM.psm1'
    # Set by release-please from the merged pull request titles; see CONTRIBUTING.md.
    ModuleVersion        = '6.52.1' # x-release-please-version
    GUID                 = '08c1f0fc-8b41-4102-a4a7-847ac770437b'
    Author               = 'Massokissed'
    CompanyName          = 'Massokissed'
    Copyright            = '(c) Massokissed. All rights reserved.'
    Description          = 'Builds and looks after Hyper-V development VMs, unattended: Windows 11, Visual Studio, SQL Server and each VM''s own tooling, rebuilt automatically before the Windows evaluation expires.'
    PowerShellVersion    = '7.6'
    CompatiblePSEditions = @('Core')

    FunctionsToExport    = @(
        'Approve-LazyVMSecurityFinding'
        'Build-LazyVM'
        'Convert-LazyVMInstallation'
        'Export-LazyVMRecoveryKey'
        'Export-LazyVMTemplate'
        'Get-LazyVM'
        'Get-LazyVMBuildPhase'
        'Get-LazyVMConfigTemplate'
        'Get-LazyVMCredential'
        'Get-LazyVMDashboard'
        'Get-LazyVMLicense'
        'Get-LazyVMLog'
        'Get-LazyVMRecoveryKey'
        'Get-LazyVMRemovalPlan'
        'Get-LazyVMRestorePoint'
        'Get-LazyVMSecurityFinding'
        'Get-LazyVMSetting'
        'Get-LazyVMTooling'
        'Invoke-LazyVMMaintenance'
        'Test-LazyVM'
        'Invoke-LazyVMRebuild'
        'New-LazyVM'
        'Register-LazyVMMaintenance'
        'Remove-LazyVM'
        'Resize-LazyVMDisk'
        'Restore-LazyVMState'
        'Restore-LazyVMTooling'
        'Revoke-LazyVMSecurityFinding'
        'Save-LazyVMState'
        'Save-LazyVMTooling'
        'Set-LazyVMCredential'
        'Set-LazyVMRoot'
        'Show-LazyVM'
        'Show-LazyVMHelp'
        'Start-LazyVMMaintenance'
        'Stop-LazyVMBuild'
    )
    CmdletsToExport      = @()
    VariablesToExport    = @()
    AliasesToExport      = @('LazyVM')

    PrivateData          = @{
        PSData = @{
            Tags       = @('Hyper-V', 'VM', 'VisualStudio', 'SQLServer', 'DevBox', 'Windows')
            ProjectUri = 'https://github.com/downerboy/LazyVM'
            LicenseUri = 'https://github.com/downerboy/LazyVM/blob/main/LICENSE.md'
            # Left empty: release-please tags v<ModuleVersion>, and the alpha
            # releases are marked as pre-releases on GitHub instead.
            Prerelease = ''
        }
    }
}
