# PublicCommands.Tests.ps1
# What the public commands decide for themselves: confirmations, outcomes
# and output. The work they hand to the private functions is mocked, so
# nothing here needs Hyper-V, the registry or a guest.

BeforeAll {
    . (Join-Path -Path $PSScriptRoot -ChildPath 'TestHelpers.ps1')
    Import-LazyVMModule

    $module = 'LazyVM'

    # Initialize-CommandRun is mocked in most tests, returning this context
    # instead of reading settings files. Classes defined in a module are only
    # visible inside it, so the context is made there.
    $testVM = InModuleScope $module { [VMContext]::new(@{ VMName = 'Alpha'; LogFile = 'Alpha.log' }) }

    function New-TestRoot {
        <# A root folder with one empty VM profile per name given. #>
        param([string[]]$VMs = @())

        $root = Join-Path -Path $TestDrive -ChildPath ([guid]::NewGuid().ToString('N'))
        foreach ($vm in $VMs) {
            $folder = Join-Path -Path $root -ChildPath "$vm/Config"
            New-Item -ItemType Directory -Path $folder -Force | Out-Null
            Set-Content -LiteralPath (Join-Path -Path $folder -ChildPath 'VM.json') -Value '{ "vCPU": 6 }'
        }
        return $root
    }
}

Describe 'Remove-LazyVM' {
    BeforeEach {
        Mock -ModuleName $module Assert-Administrator { }
        # GetNewClosure keeps only this block's own variables.
        $vm = $testVM
        Mock -ModuleName $module Initialize-CommandRun { $vm }.GetNewClosure()
        Mock -ModuleName $module Complete-CommandRun { }
        Mock -ModuleName $module Get-VMRemovalContext { [pscustomobject]@{ Files = @('x') } }
        Mock -ModuleName $module Invoke-VMRemoval { 'Removed' }
        Mock -ModuleName $module Write-LogEntry { }
    }

    It 'lists what would go and deletes nothing with -WhatIf' {
        Remove-LazyVM -Name Alpha -WhatIf

        Should -Invoke -ModuleName $module Get-VMRemovalContext -Times 1
        Should -Invoke -ModuleName $module Invoke-VMRemoval -Times 0
        Should -Invoke -ModuleName $module Initialize-CommandRun -Times 1 -Exactly -ParameterFilter { -not $Exclusive }
    }

    It 'deletes without asking with -Force' {
        Remove-LazyVM -Name Alpha -Force

        Should -Invoke -ModuleName $module Invoke-VMRemoval -Times 1
    }

    It 'holds the VM''s run lock as Remove, so it is refused while another run holds it (#453)' {
        Remove-LazyVM -Name Alpha -Force

        Should -Invoke -ModuleName $module Initialize-CommandRun -Times 1 -Exactly -ParameterFilter { $Exclusive -and -not $SkipWhenBusy -and $Title -eq 'Remove' }
    }

    It 'does nothing more, and leaves no run record, when there is nothing to remove' {
        Mock -ModuleName $module Get-VMRemovalContext { $null }
        Mock -ModuleName $module Undo-VMRunRecord { }

        Remove-LazyVM -Name Alpha -Force

        Should -Invoke -ModuleName $module Invoke-VMRemoval -Times 0
        Should -Invoke -ModuleName $module Undo-VMRunRecord -Times 1 -Exactly
    }

    It 'leaves no run record when the removal is not confirmed, which -WhatIf stands in for here (#453)' {
        Mock -ModuleName $module Undo-VMRunRecord { }

        Remove-LazyVM -Name Alpha -WhatIf

        Should -Invoke -ModuleName $module Invoke-VMRemoval -Times 0
        Should -Invoke -ModuleName $module Undo-VMRunRecord -Times 1 -Exactly
    }

    It 'reports a removal that could not finish as an error' {
        Mock -ModuleName $module Invoke-VMRemoval { 'Incomplete' }

        { Remove-LazyVM -Name Alpha -Force } | Should -Throw -ExpectedMessage '*only partly removed*'
    }

    It 'always cleans up after itself' {
        Mock -ModuleName $module Get-VMRemovalContext { throw 'boom' }

        { Remove-LazyVM -Name Alpha -Force } | Should -Throw
        Should -Invoke -ModuleName $module Complete-CommandRun -Times 1
    }
}

Describe 'Get-LazyVMRemovalPlan (#454)' {
    BeforeEach {
        Mock -ModuleName $module Assert-Administrator { }
        Mock -ModuleName $module Resolve-LazyVMRoot { [pscustomobject]@{ Path = 'D:\DevVM'; Source = 'test' } }
        Mock -ModuleName $module Read-VMSetting { [pscustomobject]@{ Settings = @{ VMName = 'Alpha'; Root = 'D:\DevVM' } } }
        Mock -ModuleName $module Start-Log { }
        Mock -ModuleName $module Write-LogEntry { }
        Mock -ModuleName $module Get-VMRemovalPreview {
            [pscustomobject]@{
                Machine         = [pscustomobject]@{ State = 'Off' }
                CheckpointCount = 3
                Tasks           = @('LazyVM-Maintain-Alpha')
                Items           = @(
                    [pscustomobject]@{ Kind = 'Folder'; Path = 'D:\DevVM\Alpha'; Size = [double]2GB }
                    [pscustomobject]@{ Kind = 'File'; Path = 'E:\Alpha-SQL.vhdx'; Size = [double]1GB }
                )
                Total           = [double]3GB
                Kept            = @([pscustomobject]@{ Path = 'E:\Shared'; Reason = 'VM ''Beta'' also uses E:\Shared' })
                WorkDisks       = @([pscustomobject]@{ Name = 'The Dev Drive'; Path = 'D:\DevVM\Alpha\Disks\Alpha-DevDrive.vhdx'; Size = [double]1GB; Advice = 'Push it first.' })
            }
        }
    }

    It 'returns what would be deleted and kept as one object, reading everything read-only' {
        $plan = Get-LazyVMRemovalPlan -Name Alpha

        $plan.PSObject.TypeNames | Should -Contain 'LazyVM.RemovalPlan'
        $plan.Name | Should -Be 'Alpha'
        $plan.HyperVState | Should -Be 'Off'
        $plan.CheckpointCount | Should -Be 3
        $plan.Tasks | Should -Be @('LazyVM-Maintain-Alpha')
        @($plan.Items | ForEach-Object { "$($_.Kind) $($_.Path)" }) | Should -Be @('Folder D:\DevVM\Alpha', 'File E:\Alpha-SQL.vhdx')
        $plan.Items[0].PSObject.TypeNames | Should -Contain 'LazyVM.RemovalItem'
        $plan.Total | Should -Be ([double]3GB)
        $plan.Kept[0].Reason | Should -BeLike '*Beta*'
        $plan.WorkDisks[0].Name | Should -Be 'The Dev Drive'
        Should -Invoke -ModuleName $module Read-VMSetting -Times 1 -Exactly -ParameterFilter { $ReadOnly -and $VMName -eq 'Alpha' }
        Should -Invoke -ModuleName $module Get-VMRemovalPreview -Times 1 -Exactly -ParameterFilter { $ReadOnly }
    }

    It 'writes nothing to the VM''s log' {
        $null = Get-LazyVMRemovalPlan -Name Alpha

        Should -Invoke -ModuleName $module Start-Log -Times 0 -Exactly
        Should -Invoke -ModuleName $module Write-LogEntry -Times 0 -Exactly
    }

    It 'returns an empty plan when nothing of the VM is left' {
        Mock -ModuleName $module Get-VMRemovalPreview { }

        $plan = Get-LazyVMRemovalPlan -Name Alpha

        $plan.Name | Should -Be 'Alpha'
        $plan.HyperVState | Should -BeNullOrEmpty
        @($plan.Items).Count | Should -Be 0
        @($plan.Tasks).Count | Should -Be 0
        $plan.Total | Should -Be 0
    }

    It 'always needs the VM''s name, as Remove-LazyVM does' {
        (Get-Command -Name Get-LazyVMRemovalPlan).Parameters['Name'].Attributes.Where({ $_ -is [System.Management.Automation.ParameterAttribute] }).Mandatory | Should -BeTrue
    }
}

Describe 'Invoke-LazyVMMaintenance' {
    BeforeEach {
        Mock -ModuleName $module Assert-Administrator { }
        # GetNewClosure keeps only this block's own variables.
        $vm = $testVM
        Mock -ModuleName $module Initialize-CommandRun { $vm }.GetNewClosure()
        Mock -ModuleName $module Complete-CommandRun { }
        Mock -ModuleName $module Sync-VMProfile { }
        Mock -ModuleName $module Write-LogEntry { }
        Mock -ModuleName $module Invoke-Rebuild { $true }
    }

    It 'returns <Expected> when maintenance leaves <Step>' -ForEach @(
        @{ Step = 'None'; Expected = 'None'; Rebuilds = 0 }
        @{ Step = 'Rearmed'; Expected = 'Rearmed'; Rebuilds = 0 }
        @{ Step = 'Rebuild'; Expected = 'Rebuilt'; Rebuilds = 1 }
    ) {
        Mock -ModuleName $module Invoke-Maintenance { $Step }.GetNewClosure()

        Invoke-LazyVMMaintenance -Name Alpha | Should -Be $Expected
        Should -Invoke -ModuleName $module Invoke-Rebuild -Times $Rebuilds -Exactly
    }

    It 'fails, so the scheduled task shows it, when maintenance could not run' {
        Mock -ModuleName $module Invoke-Maintenance { 'Error' }

        { Invoke-LazyVMMaintenance -Name Alpha } | Should -Throw -ExpectedMessage '*could not run*'
    }

    It 'fails when a rebuild does not complete' {
        Mock -ModuleName $module Invoke-Maintenance { 'Rebuild' }
        Mock -ModuleName $module Invoke-Rebuild { $false }

        { Invoke-LazyVMMaintenance -Name Alpha } | Should -Throw -ExpectedMessage '*did not complete cleanly*'
    }

    It 'says what a run would do and changes nothing with -WhatIf (#18)' {
        Mock -ModuleName $module Get-MaintenancePreview { 'Run the daily checks' }
        Mock -ModuleName $module Invoke-Maintenance { 'None' }

        $result = @(Invoke-LazyVMMaintenance -Name Alpha -WhatIf)

        $result.Count | Should -Be 0
        Should -Invoke -ModuleName $module Get-MaintenancePreview -Times 1 -Exactly
        Should -Invoke -ModuleName $module Invoke-Maintenance -Times 0
        Should -Invoke -ModuleName $module Sync-VMProfile -Times 0
        Should -Invoke -ModuleName $module Initialize-CommandRun -Times 1 -Exactly -ParameterFilter { -not $RecordHardware -and -not $Exclusive }
    }

    It 'holds the VM''s run lock, and skips rather than fails while a build or rebuild holds it (#425)' {
        Mock -ModuleName $module Invoke-Maintenance { 'None' }

        $null = Invoke-LazyVMMaintenance -Name Alpha

        Should -Invoke -ModuleName $module Initialize-CommandRun -Times 1 -Exactly -ParameterFilter { $Exclusive -and $SkipWhenBusy -and $Title -eq 'Maintenance' }
    }
}

Describe 'Invoke-LazyVMRebuild' {
    BeforeEach {
        Mock -ModuleName $module Assert-Administrator { }
        $vm = $testVM
        Mock -ModuleName $module Initialize-CommandRun { $vm }.GetNewClosure()
        Mock -ModuleName $module Complete-CommandRun { }
        Mock -ModuleName $module Sync-VMProfile { }
        Mock -ModuleName $module Write-LogEntry { }
        Mock -ModuleName $module Invoke-Rebuild { $true }
    }

    It 'records nothing and rebuilds nothing with -WhatIf (#292)' {
        Invoke-LazyVMRebuild -Name Alpha -WhatIf

        Should -Invoke -ModuleName $module Invoke-Rebuild -Times 0
        Should -Invoke -ModuleName $module Sync-VMProfile -Times 0
        Should -Invoke -ModuleName $module Initialize-CommandRun -Times 1 -Exactly -ParameterFilter { -not $RecordHardware -and -not $Exclusive }
    }

    It 'holds the VM''s run lock, and is refused while another run holds it (#425)' {
        Invoke-LazyVMRebuild -Name Alpha -Force

        Should -Invoke -ModuleName $module Initialize-CommandRun -Times 1 -Exactly -ParameterFilter { $Exclusive -and -not $SkipWhenBusy -and $Title -eq 'Rebuild' }
    }
}

Describe 'Build-LazyVM' {
    BeforeEach {
        Mock -ModuleName $module Initialize-BuildTarget { }
        Mock -ModuleName $module Register-RebuildSchedule { }
        Mock -ModuleName $module Register-TrustedHostPath { }
        # Run by its owner, not a scheduled task.
        Mock -ModuleName $module Test-Unattended { $false }
        Mock -ModuleName $module Assert-Administrator { }
        # GetNewClosure keeps only this block's own variables.
        $vm = $testVM
        Mock -ModuleName $module Initialize-CommandRun { $vm }.GetNewClosure()
        Mock -ModuleName $module Complete-CommandRun { }
        Mock -ModuleName $module Sync-VMProfile { }
        Mock -ModuleName $module Write-LogEntry { }
        Mock -ModuleName $module Save-GuestPersistenceBaseline { 'stray' }
    }

    It 'stops quietly, without an error, when the host is restarting to turn on Hyper-V' {
        Mock -ModuleName $module Invoke-VMBuild { 'RestartPending' }

        { Build-LazyVM -Name Alpha } | Should -Not -Throw
        Should -Invoke -ModuleName $module Write-LogEntry -ParameterFilter { $Message -like '*restarting*' }
    }

    It 'does not call the VM ready when a phase finished with problems (#226)' {
        Mock -ModuleName $module Invoke-VMBuild { 'CompleteWithProblems' }

        Build-LazyVM -Name Alpha

        Should -Invoke -ModuleName $module Write-LogEntry -Times 0 -ParameterFilter { $Message -like '*is ready*' }
        Should -Invoke -ModuleName $module Write-LogEntry -ParameterFilter { $Message -like '*some steps failed*' -and $Level -eq 'WARN' }
    }

    It 'brings the VM''s configuration up to date before building' {
        Mock -ModuleName $module Invoke-VMBuild { 'Complete' }

        Build-LazyVM -Name Alpha

        Should -Invoke -ModuleName $module Sync-VMProfile -Times 1
    }

    It 'passes -FromPhase and -NoUnattend on' {
        Mock -ModuleName $module Invoke-VMBuild { 'Complete' }

        Build-LazyVM -Name Alpha -FromPhase 7 -NoUnattend

        Should -Invoke -ModuleName $module Invoke-VMBuild -ParameterFilter { $FromPhase -eq 7 -and $NoUnattend }
    }

    It 'records the security baseline once the phases are done, but not while the host restarts (#290)' {
        Mock -ModuleName $module Invoke-VMBuild { 'CompleteWithProblems' }
        Build-LazyVM -Name Alpha
        Should -Invoke -ModuleName $module Save-GuestPersistenceBaseline -Times 1 -Exactly

        Mock -ModuleName $module Invoke-VMBuild { 'RestartPending' }
        Build-LazyVM -Name Alpha
        Should -Invoke -ModuleName $module Save-GuestPersistenceBaseline -Times 1 -Exactly
    }

    It 'schedules the daily maintenance for a successful build' {
        Mock -ModuleName $module Invoke-VMBuild { 'Complete' }

        Build-LazyVM -Name Alpha

        Should -Invoke -ModuleName $module Register-RebuildSchedule -Times 1
    }

    It 'still finishes a good build when the maintenance cannot be scheduled' {
        Mock -ModuleName $module Invoke-VMBuild { 'Complete' }
        Mock -ModuleName $module Register-RebuildSchedule { throw 'no task scheduler' }

        { Build-LazyVM -Name Alpha } | Should -Not -Throw
        Should -Invoke -ModuleName $module Write-LogEntry -ParameterFilter { $Message -like '*could not be scheduled*' }
    }

    It 'has the maintenance scheduled already when the host restarts part-way, since the build that carries on is unattended (#284)' {
        Mock -ModuleName $module Invoke-VMBuild { 'RestartPending' }

        Build-LazyVM -Name Alpha

        Should -Invoke -ModuleName $module Register-RebuildSchedule -Times 1 -Exactly
    }

    It 'sets up nothing and builds nothing with -WhatIf (#18)' {
        Mock -ModuleName $module Invoke-VMBuild { 'Complete' }

        Build-LazyVM -Name Alpha -FromPhase 7 -WhatIf

        Should -Invoke -ModuleName $module Initialize-BuildTarget -Times 0
        Should -Invoke -ModuleName $module Invoke-VMBuild -Times 0
        Should -Invoke -ModuleName $module Register-RebuildSchedule -Times 0
    }

    It 'passes -ConfigTemplate on to the first-use set-up' {
        Mock -ModuleName $module Invoke-VMBuild { 'Complete' }

        Build-LazyVM -Name Alpha -ConfigTemplate PlainWindows

        Should -Invoke -ModuleName $module Initialize-BuildTarget -ParameterFilter { $Name -eq 'Alpha' -and $ConfigTemplate -eq 'PlainWindows' }
    }

    It 'holds the VM''s run lock; by hand it is refused while another run holds it, and the resume task skips (#425)' -ForEach @(
        @{ Unattended = $false }
        @{ Unattended = $true }
    ) {
        Mock -ModuleName $module Test-Unattended { $Unattended }.GetNewClosure()
        Mock -ModuleName $module Invoke-VMBuild { 'Complete' }

        Build-LazyVM -Name Alpha

        Should -Invoke -ModuleName $module Initialize-CommandRun -Times 1 -Exactly -ParameterFilter { $Exclusive -and $SkipWhenBusy -eq $Unattended -and $Title -eq 'Build' }
    }

    It 'records a build that finished with problems, or waits for the host to restart, as such (#425)' -ForEach @(
        @{ Outcome = 'CompleteWithProblems'; Expected = 'CompletedWithProblems' }
        @{ Outcome = 'RestartPending'; Expected = 'WaitingForRestart' }
    ) {
        Mock -ModuleName $module Invoke-VMBuild { $Outcome }.GetNewClosure()
        Mock -ModuleName $module Set-VMRunOutcome { }

        Build-LazyVM -Name Alpha

        Should -Invoke -ModuleName $module Set-VMRunOutcome -Times 1 -Exactly -ParameterFilter { $Status -eq $Expected }
    }

    It 'refuses a phase that does not exist' {
        { Build-LazyVM -Name Alpha -FromPhase 9 } | Should -Throw -ExpectedMessage '*There is no build phase 9*'
    }

    Context '-UserName (#424)' {
        BeforeEach {
            Mock -ModuleName $module Invoke-VMBuild { 'Complete' }
            Mock -ModuleName $module Get-GuestCredential { }
            Mock -ModuleName $module Set-StoredGuestCredential { $true }
        }

        It 'stores the account with a generated password before anything else, for a VM with no credential yet' {
            $script:order = [System.Collections.Generic.List[string]]::new()
            Mock -ModuleName $module Set-StoredGuestCredential { $script:order.Add("credential $($Credential.UserName)"); $true }
            Mock -ModuleName $module Register-RebuildSchedule { $script:order.Add('schedule') }
            Mock -ModuleName $module Invoke-VMBuild { $script:order.Add('phases'); 'Complete' }

            Build-LazyVM -Name Alpha -UserName sean

            $script:order -join ',' | Should -Be 'credential sean,schedule,phases'
            Should -Invoke -ModuleName $module Set-StoredGuestCredential -Times 1 -Exactly -ParameterFilter { $Credential.Password.Length -eq 0 }
        }

        It 'leaves a stored credential for the same account alone, so the build can be run again' {
            Mock -ModuleName $module Get-GuestCredential { [pscredential]::new('sean', [securestring]::new()) }

            Build-LazyVM -Name Alpha -UserName sean

            Should -Invoke -ModuleName $module Set-StoredGuestCredential -Times 0
            Should -Invoke -ModuleName $module Invoke-VMBuild -Times 1 -Exactly
        }

        It 'refuses another account than the one stored, builds nothing, and says how to change it' {
            Mock -ModuleName $module Get-GuestCredential { [pscredential]::new('devadmin', [securestring]::new()) }

            { Build-LazyVM -Name Alpha -UserName sean } | Should -Throw -ExpectedMessage "*'devadmin' is already stored*Set-LazyVMCredential -Name Alpha*"
            Should -Invoke -ModuleName $module Set-StoredGuestCredential -Times 0
            Should -Invoke -ModuleName $module Register-RebuildSchedule -Times 0
            Should -Invoke -ModuleName $module Invoke-VMBuild -Times 0
        }

        It 'refuses <UserName>, which Windows cannot use for a local account' -ForEach @(
            @{ UserName = 'sean@example.com' }
            @{ UserName = 'DOMAIN\sean' }
            @{ UserName = 'two words' }
            @{ UserName = 'a-name-longer-than-20' }
        ) {
            { Build-LazyVM -Name Alpha -UserName $UserName } | Should -Throw -ExpectedMessage "*'$UserName' cannot be used as the account name*"
        }

        It 'stores nothing with -WhatIf, and says which account the build would use' {
            Build-LazyVM -Name Alpha -UserName sean -WhatIf -InformationVariable info 6>$null

            Should -Invoke -ModuleName $module Set-StoredGuestCredential -Times 0
            Should -Invoke -ModuleName $module Initialize-BuildTarget -Times 0
        }

        It 'does not look at the stored credential without -UserName' {
            Build-LazyVM -Name Alpha

            Should -Invoke -ModuleName $module Get-GuestCredential -Times 0
            Should -Invoke -ModuleName $module Set-StoredGuestCredential -Times 0
        }
    }
}

Describe 'Restore-LazyVMTooling' {
    BeforeEach {
        Mock -ModuleName $module Assert-Administrator { }
        # GetNewClosure keeps only this block's own variables.
        $vm = $testVM
        Mock -ModuleName $module Initialize-CommandRun { $vm }.GetNewClosure()
        Mock -ModuleName $module Complete-CommandRun { }
        Mock -ModuleName $module Write-LogEntry { }
        Mock -ModuleName $module Invoke-ToolingRevert { }
    }

    It 'changes nothing with -WhatIf' {
        Mock -ModuleName $module Undo-VMRunRecord { }

        Restore-LazyVMTooling -Name Alpha -RestorePoint 20261008-193000 -WhatIf

        Should -Invoke -ModuleName $module Invoke-ToolingRevert -Times 0
        Should -Invoke -ModuleName $module Initialize-CommandRun -Times 1 -Exactly -ParameterFilter { -not $Exclusive }
        # The branch a "No" to the question takes, too: no run is recorded (#453).
        Should -Invoke -ModuleName $module Undo-VMRunRecord -Times 1 -Exactly
    }

    It 'holds the VM''s run lock as Restore, so it is refused while another run holds it (#453)' {
        Restore-LazyVMTooling -Name Alpha -RestorePoint 20261008-193000 -Force

        Should -Invoke -ModuleName $module Initialize-CommandRun -Times 1 -Exactly -ParameterFilter { $Exclusive -and -not $SkipWhenBusy -and $Title -eq 'Restore' }
    }

    It 'takes a restore point from Get-LazyVMRestorePoint through the pipeline' {
        [pscustomobject]@{ Name = 'Alpha'; RestorePoint = '20261008-193000' } | Restore-LazyVMTooling -Force

        Should -Invoke -ModuleName $module Invoke-ToolingRevert -ParameterFilter { $Stamp -eq '20261008-193000' }
    }

    It 'refuses something that is not a restore point' {
        { Restore-LazyVMTooling -Name Alpha -RestorePoint 'yesterday' -Force } | Should -Throw -ExpectedMessage '*is not a restore point*'
    }
}

Describe 'Resize-LazyVMDisk' {
    BeforeEach {
        Mock -ModuleName $module Assert-Administrator { }
        # GetNewClosure keeps only this block's own variables.
        $vm = $testVM
        Mock -ModuleName $module Initialize-CommandRun { $vm }.GetNewClosure()
        Mock -ModuleName $module Complete-CommandRun { }
        Mock -ModuleName $module Write-LogEntry { }
        Mock -ModuleName $module Get-DiskResizePlan { [pscustomobject]@{ Disk = 'OS'; Label = 'OS disk'; NewBytes = 250GB; Checkpoints = @('x') } }
        Mock -ModuleName $module Write-DiskResizePlan { }
        Mock -ModuleName $module Invoke-DiskResize { }
    }

    It 'checks and lists everything, and changes nothing, with -WhatIf' {
        Mock -ModuleName $module Undo-VMRunRecord { }

        Resize-LazyVMDisk -Name Alpha -Disk OS -SizeGB 250 -WhatIf

        Should -Invoke -ModuleName $module Get-DiskResizePlan -Times 1 -Exactly -ParameterFilter { $Disk -eq 'OS' -and $SizeGB -eq 250 }
        Should -Invoke -ModuleName $module Write-DiskResizePlan -Times 1 -Exactly
        Should -Invoke -ModuleName $module Invoke-DiskResize -Times 0 -Exactly
        Should -Invoke -ModuleName $module Initialize-CommandRun -Times 1 -Exactly -ParameterFilter { -not $Exclusive }
        # The branch a "No" to the question takes, too: no run is recorded.
        Should -Invoke -ModuleName $module Undo-VMRunRecord -Times 1 -Exactly
    }

    It 'holds the VM''s run lock as Resize, so maintenance cannot take a checkpoint in the middle of it' {
        Resize-LazyVMDisk -Name Alpha -Disk OS -SizeGB 250 -Force

        Should -Invoke -ModuleName $module Initialize-CommandRun -Times 1 -Exactly -ParameterFilter { $Exclusive -and -not $SkipWhenBusy -and $Title -eq 'Resize' }
        Should -Invoke -ModuleName $module Invoke-DiskResize -Times 1 -Exactly
    }

    It 'asks before changing anything, as a High impact command' {
        (Get-Command Resize-LazyVMDisk).ScriptBlock.Attributes.Where({ $_ -is [System.Management.Automation.CmdletBindingAttribute] }).ConfirmImpact | Should -Be 'High'
    }

    It 'offers exactly the disks it knows how to find' {
        $offered = (Get-Command Resize-LazyVMDisk).Parameters['Disk'].Attributes.Where({ $_ -is [System.Management.Automation.ValidateSetAttribute] }).ValidValues
        $known = InModuleScope $module { @($script:ResizableDisks.Keys) }

        $offered | Should -Be $known
    }
}

Describe 'Get-LazyVMSetting' {
    BeforeEach {
        $root = New-TestRoot -VMs 'Alpha'
        Mock -ModuleName $module Resolve-LazyVMRoot { [pscustomobject]@{ Path = $root; Source = 'a test' } }.GetNewClosure()
    }

    It 'lists every setting with its value, source and description' {
        $settings = @(Get-LazyVMSetting -Name Alpha)
        $schemaCount = InModuleScope $module { @((Get-SettingsSchema).properties.Keys | Where-Object { $_ -ne '$schema' }).Count }

        $settings.Count | Should -Be $schemaCount
        $settings.Name | Select-Object -Unique | Should -Be 'Alpha'
        $vcpu = $settings | Where-Object Setting -eq 'vCPU'
        $vcpu.Value | Should -Be 6
        $vcpu.Source | Should -Be 'Alpha\Config\VM.json'
        $vcpu.Description | Should -Not -BeNullOrEmpty
        ($settings | Where-Object Setting -eq 'MemMaxGB').Source | Should -Be 'Default'
    }

    It 'filters by setting name, with wildcards' {
        @(Get-LazyVMSetting -Name Alpha -Setting 'Mem*').Setting | Should -Be @('MemStartGB', 'MemMinGB', 'MemMaxGB')
    }
}

Describe 'Pipeline input' {
    It '<_> takes Name from the pipeline, by value and by property name' -ForEach @(
        'Build-LazyVM', 'Get-LazyVM', 'Get-LazyVMCredential', 'Get-LazyVMDashboard', 'Get-LazyVMLicense', 'Get-LazyVMLog', 'Get-LazyVMRestorePoint',
        'Get-LazyVMSetting', 'Get-LazyVMTooling', 'Invoke-LazyVMMaintenance', 'Invoke-LazyVMRebuild',
        'Register-LazyVMMaintenance', 'Remove-LazyVM', 'Restore-LazyVMState', 'Save-LazyVMState',
        'Save-LazyVMTooling', 'Set-LazyVMCredential'
    ) {
        $attribute = (Get-Command -Name $_).Parameters['Name'].Attributes |
            Where-Object { $_ -is [System.Management.Automation.ParameterAttribute] }
        $attribute.ValueFromPipeline | Should -BeTrue
        $attribute.ValueFromPipelineByPropertyName | Should -BeTrue
    }

    It 'runs once per VM piped in' {
        $root = New-TestRoot -VMs 'Alpha', 'Beta'
        Mock -ModuleName $module Resolve-LazyVMRoot { [pscustomobject]@{ Path = $root; Source = 'a test' } }.GetNewClosure()

        $byObject = @(Get-LazyVM | Get-LazyVMSetting -Setting 'vCPU')
        $byName = @('Alpha', 'Beta' | Get-LazyVMSetting -Setting 'vCPU')

        $byObject.Name | Should -Be @('Alpha', 'Beta')
        $byName.Name | Should -Be @('Alpha', 'Beta')
    }
}

Describe 'New-LazyVM' {
    BeforeEach {
        $root = New-TestRoot
        Mock -ModuleName $module Resolve-LazyVMRoot { [pscustomobject]@{ Path = $root; Source = 'a test' } }.GetNewClosure()
        # Where Hyper-V is installed, the new VM must still read as not built.
        if (Get-Command -Name Get-VM -ErrorAction SilentlyContinue) {
            Mock -ModuleName $module Get-VM { }
        }
    }

    It 'creates the profile and returns the new VM' {
        $vm = New-LazyVM -Name Beta 6> $null

        $vm.Name | Should -Be 'Beta'
        $vm.State | Should -Be 'Not built'
        $vm.ProfilePath | Should -Exist
    }

    It 'creates nothing with -WhatIf' {
        New-LazyVM -Name Beta -WhatIf

        Join-Path -Path $root -ChildPath 'Beta' | Should -Not -Exist
    }

    It 'refuses a name Windows cannot use' {
        { New-LazyVM -Name 'Not Valid' } | Should -Throw -ExpectedMessage "*cannot be used as a VM name*"
    }

    It 'starts the profile from a config template with -ConfigTemplate' {
        $vm = New-LazyVM -Name Beta -ConfigTemplate PlainWindows 6> $null

        (Get-Content -LiteralPath $vm.ProfilePath -Raw | ConvertFrom-Json).InstallSqlServer | Should -BeFalse
    }

    It 'refuses -ConfigTemplate together with -From' {
        { New-LazyVM -Name Gamma -From Beta -ConfigTemplate PlainWindows } | Should -Throw -ExpectedMessage '*Parameter set cannot be resolved*'
    }
}

Describe 'Export-LazyVMTemplate (#250)' {
    BeforeEach {
        $root = New-TestRoot -VMs 'Alpha'
        Mock -ModuleName $module Resolve-LazyVMRoot { [pscustomobject]@{ Path = $root; Source = 'a test' } }.GetNewClosure()
    }

    It 'names the template after the VM unless told otherwise, and returns the file' {
        $file = Export-LazyVMTemplate -Name Alpha

        $file.FullName | Should -Be (Join-Path -Path $root -ChildPath 'Shared/Templates/Alpha.json')
        (Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json).Name | Should -Be 'Alpha'
    }

    It 'uses -TemplateName' {
        $file = Export-LazyVMTemplate -Name Alpha -TemplateName WebDev

        (Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json).Name | Should -Be 'WebDev'
    }

    It 'checks its write in the LazyVM folder for reparse points (#286)' {
        $seen = @{}
        Mock -ModuleName $module Export-VMTemplate { $seen.Root = & (Get-Module LazyVM) { $script:RunRoot }; Join-Path -Path $Root -ChildPath 'Alpha/Config/VM.json' }.GetNewClosure()

        $null = Export-LazyVMTemplate -Name Alpha

        $seen.Root | Should -Be $root
        InModuleScope $module { "$script:RunRoot" } | Should -Be ''
    }

    It 'writes nothing with -WhatIf' {
        Export-LazyVMTemplate -Name Alpha -WhatIf

        Join-Path -Path $root -ChildPath 'Shared/Templates' | Should -Not -Exist
    }

    It 'refuses a name already taken even with -WhatIf' {
        { Export-LazyVMTemplate -Name Alpha -TemplateName Developer -WhatIf } | Should -Throw -ExpectedMessage "*already a config template named 'Developer'*"
    }
}

Describe 'Get-ModuleImportCommand (#284)' {
    It 'imports an installed module by its folder above the version, so the task loads the newest version installed' {
        Mock -ModuleName $module Get-LazyVMModuleBase { 'C:\Users\sean\AppData\Local\LazyVM\Modules\LazyVM\6.0.0' }

        InModuleScope $module { Get-ModuleImportCommand } | Should -Be "Import-Module -Name 'C:\Users\sean\AppData\Local\LazyVM\Modules\LazyVM'"
    }

    It 'imports a module that is not in a version folder by its manifest' {
        Mock -ModuleName $module Get-LazyVMModuleBase { 'S:\Source\LazyVM\src\LazyVM' }

        InModuleScope $module { Get-ModuleImportCommand } | Should -Be "Import-Module -Name 'S:\Source\LazyVM\src\LazyVM\LazyVM.psd1'"
    }
}

Describe 'Initialize-BuildTarget' {
    BeforeEach {
        $root = Join-Path -Path $TestDrive -ChildPath ([guid]::NewGuid().ToString('N'))
        Mock -ModuleName $module Set-RegisteredRoot { }
        # No machine-wide install from before #284.
        Mock -ModuleName $module Get-RegisteredRoot { $null } -ParameterFilter { $Key -like 'HKLM:*' }
        Mock -ModuleName $module Get-DefaultRoot { $root }.GetNewClosure()
        # The folder's access is tested in PerUser.Tests.ps1; here it only has to be there.
        Mock -ModuleName $module Initialize-RootFolder { New-Item -ItemType Directory -Path $Path -Force | Out-Null }
    }

    It 'chooses and records the LazyVM folder on first use, and creates the profile' {
        Mock -ModuleName $module Get-RegisteredRoot { $null }

        InModuleScope $module { Initialize-BuildTarget -Name 'DevBox' } 6> $null

        Should -Invoke -ModuleName $module Set-RegisteredRoot -Times 1 -ParameterFilter { $Path -eq $root }
        Join-Path -Path $root -ChildPath 'DevBox/Config/VM.json' | Should -Exist
        Join-Path -Path $root -ChildPath 'Shared/Config/LazyVM.Settings.json' | Should -Exist
    }

    It 'leaves a chosen folder and an existing profile alone' {
        Mock -ModuleName $module Get-RegisteredRoot { $root }.GetNewClosure()
        New-Item -ItemType Directory -Path (Join-Path -Path $root -ChildPath 'DevBox/Config') -Force | Out-Null
        Set-Content -LiteralPath (Join-Path -Path $root -ChildPath 'DevBox/Config/VM.json') -Value '{ "vCPU": 6 }'

        InModuleScope $module { Initialize-BuildTarget -Name 'DevBox' } 6> $null

        Should -Invoke -ModuleName $module Set-RegisteredRoot -Times 0
        (Get-Content -LiteralPath (Join-Path -Path $root -ChildPath 'DevBox/Config/VM.json') -Raw).Trim() | Should -Be '{ "vCPU": 6 }'
    }

    It 'creates the profile from the config template given' {
        Mock -ModuleName $module Get-RegisteredRoot { $root }.GetNewClosure()

        InModuleScope $module { Initialize-BuildTarget -Name 'DevBox' -ConfigTemplate 'PlainWindows' } 6> $null

        (Get-Content -LiteralPath (Join-Path -Path $root -ChildPath 'DevBox/Config/VM.json') -Raw | ConvertFrom-Json).InstallVisualStudio | Should -BeFalse
    }

    It 'leaves an existing profile alone, and warns that the config template was not used' {
        Mock -ModuleName $module Get-RegisteredRoot { $root }.GetNewClosure()
        New-Item -ItemType Directory -Path (Join-Path -Path $root -ChildPath 'DevBox/Config') -Force | Out-Null
        Set-Content -LiteralPath (Join-Path -Path $root -ChildPath 'DevBox/Config/VM.json') -Value '{ "vCPU": 6 }'

        $warnings = InModuleScope $module { Initialize-BuildTarget -Name 'DevBox' -ConfigTemplate 'PlainWindows' 3>&1 6> $null }

        (Get-Content -LiteralPath (Join-Path -Path $root -ChildPath 'DevBox/Config/VM.json') -Raw).Trim() | Should -Be '{ "vCPU": 6 }'
        $warnings | Should -BeLike "*already has a profile*PlainWindows*not used*"
    }

    It 'asks for a name when there are no VMs yet' {
        Mock -ModuleName $module Get-RegisteredRoot { $root }.GetNewClosure()

        { InModuleScope $module { Initialize-BuildTarget } } | Should -Throw -ExpectedMessage '*Build-LazyVM -Name DevBox*'
    }
}

Describe 'Get-MissingProductExtension' {
    BeforeAll {
        $product = @{
            Extensions     = @('https://marketplace.visualstudio.com/items?itemName=A.One')
            UserExtensions = @(
                @{ Id = 'two'; DisplayName = 'Two'; Publisher = 'B'; MarketplaceItem = 'B.Two' }
                @{ Id = 'three'; DisplayName = 'Three'; Publisher = 'C' }
            )
        }
    }

    It 'lists everything when the guest has none of them' {
        $missing = InModuleScope $module -Parameters @{ Product = $product } {
            param($Product)
            Get-MissingProductExtension -Product ([ToolingProduct]::FromObject($Product)) -Observed $null
        }
        @($missing).Count | Should -Be 3
        @($missing | Where-Object { $_.Link }).Count | Should -Be 2
    }

    It 'leaves out what the guest has, by link or by id' {
        $observed = @{
            Extensions     = @('https://marketplace.visualstudio.com/items?itemName=B.Two')
            UserExtensions = @(@{ Id = 'three' })
        }
        $missing = InModuleScope $module -Parameters @{ Product = $product; Observed = $observed } {
            param($Product, $Observed)
            Get-MissingProductExtension -Product ([ToolingProduct]::FromObject($Product)) -Observed ([ToolingProduct]::FromObject($Observed))
        }
        @($missing).ForEach({ $_.Link }) | Should -Be @('https://marketplace.visualstudio.com/items?itemName=A.One')
    }
}

Describe 'Test-UnsignedExtensionAllowed' {
    It 'returns <Expected> when <Case>' -ForEach @(
        @{ Case = 'an extension is listed'; Allowed = @('Pub.Unsigned'); Expected = $true }
        @{ Case = 'no extension is listed'; Allowed = @(); Expected = $false }
        @{ Case = 'only another extension is listed'; Allowed = @('Pub.Other'); Expected = $false }
    ) {
        $links = @('https://marketplace.visualstudio.com/items?itemName=Pub.Signed', 'https://marketplace.visualstudio.com/items?itemName=Pub.Unsigned')

        InModuleScope $module -Parameters @{ Links = $links; Allowed = $Allowed } {
            param($Links, $Allowed)
            Test-UnsignedExtensionAllowed -Links $Links -Allowed $Allowed
        } | Should -Be $Expected
    }
}

Describe 'Get-GuestUserSetting' {
    It 'asks for only what is turned on' {
        $settings = @{ GuestDarkMode = $false; GuestShowFileExtensions = $true; GuestTaskbarLeft = $true; GuestHideTaskbarSearch = $false }

        $values = InModuleScope $module -Parameters @{ Settings = $settings } { param($Settings) Get-GuestUserSetting -Settings $Settings }

        @($values).ForEach({ $_.Name }) | Should -Be @('HideFileExt', 'TaskbarAl')
    }

    It 'asks for nothing when everything is off' {
        $settings = @{ GuestDarkMode = $false; GuestShowFileExtensions = $false; GuestTaskbarLeft = $false; GuestHideTaskbarSearch = $false }

        InModuleScope $module -Parameters @{ Settings = $settings } {
            param($Settings)
            @(Get-GuestUserSetting -Settings $Settings).Count
        } | Should -Be 0
    }
}

Describe 'Get-FreeControllerLocation' {
    It 'returns <Expected> when <Used> are in use' -ForEach @(
        @{ Used = @(); Expected = 0 }
        @{ Used = @(0, 1); Expected = 2 }
        @{ Used = @(0, 1, 3); Expected = 2 }
        @{ Used = @(1); Expected = 0 }
    ) {
        InModuleScope $module -Parameters @{ Used = $Used } { param($Used) Get-FreeControllerLocation -Used $Used } | Should -Be $Expected
    }

    It 'returns nothing when the controller is full' {
        InModuleScope $module { Get-FreeControllerLocation -Used (0..63) } | Should -BeNullOrEmpty
    }
}

Describe 'Test-WindowsIsoName' {
    It "returns <Expected> for '<Name>'" -ForEach @(
        @{ Name = '26100.1742.240906-0331.ge_release_svc_refresh_CLIENTENTERPRISEEVAL_OEMRET_x64FRE_en-us.iso'; Expected = $true }
        @{ Name = 'Win11Ent_Eval.iso'; Expected = $true }
        @{ Name = 'Windows 11 Enterprise.iso'; Expected = $true }
        @{ Name = 'ubuntu-24.04-desktop-amd64.iso'; Expected = $false }
        @{ Name = 'SQLServer2025-x64-ENU-EntDev.iso'; Expected = $false }
        @{ Name = 'Win11Ent_Eval.zip'; Expected = $false }
    ) {
        InModuleScope $module -Parameters @{ Name = $Name } { param($Name) Test-WindowsIsoName -Name $Name } | Should -Be $Expected
    }
}

Describe 'Show-LazyVM' {
    It 'writes the version, the LazyVM folder, each VM and the module''s folder, then the command list' {
        $root = New-TestRoot -VMs 'Alpha', 'Beta'
        Mock -ModuleName $module Resolve-LazyVMRoot { [pscustomobject]@{ Path = $root; Source = 'a test' } }

        $output = @(Show-LazyVM)

        $loaded = Get-Module -Name $module
        $output[0] | Should -Be "LazyVM $($loaded.Version)"
        $output[1] | Should -Be "Folder  : $root"
        $output[2] | Should -Be 'VMs     : Alpha'
        $output[3] | Should -Be '          Beta'
        $output[4] | Should -Be "Module  : $($loaded.ModuleBase)"

        # Then what Get-Help lists for the module: every exported command
        # with its synopsis, and none of the internal ones.
        $listed = @($output | Select-Object -Skip 5)
        $listed.Name | Sort-Object | Should -Be @($loaded.ExportedFunctions.Keys | Sort-Object)
        ($listed | Where-Object { $_.Name -eq 'Build-LazyVM' }).Synopsis | Should -Not -BeNullOrEmpty
    }

    It 'says what to do when no folder has been chosen or there are no VMs yet' {
        Mock -ModuleName $module Resolve-LazyVMRoot { throw 'LazyVM does not know which folder to keep its VMs in yet.' }

        $output = @(Show-LazyVM)

        $output[1] | Should -Be 'Folder  : LazyVM does not know which folder to keep its VMs in yet.'
        $output[2] | Should -BeLike 'VMs     : none yet*Build-LazyVM*'
        $output[3] | Should -BeLike 'Module  : *'
    }
}
