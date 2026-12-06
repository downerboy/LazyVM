# InstallMediaBoot.Tests.ps1
# Starting a VM from the Windows ISO (#605): Enter is pressed only while the
# boot loader's "Press any key" prompt can be showing, so no key reaches
# Windows Setup and cancels it. Hyper-V is mocked; nothing here touches a VM.

BeforeAll {
    . (Join-Path -Path $PSScriptRoot -ChildPath 'TestHelpers.ps1')
    Import-LazyVMModule

    $module = 'LazyVM'
}

Describe 'Start-VMFromInstallMedia (#605)' {
    BeforeEach {
        Mock -ModuleName $module Write-LogEntry { }
        Mock -ModuleName $module Start-VM { }
        $script:timeouts = [System.Collections.Generic.List[timespan]]::new()
        Mock -ModuleName $module Wait-Until { $script:timeouts.Add($Timeout); $false } -ParameterFilter { $true }
    }

    It 'starts the VM and stops pressing Enter before Windows Setup can be showing' {
        $vm = InModuleScope $module { [VMContext]::new(@{ VMName = 'Alpha' }) }

        InModuleScope $module -Parameters @{ VM = $vm } { param($VM) Start-VMFromInstallMedia -VM $VM }

        Should -Invoke -ModuleName $module Start-VM -Times 1 -Exactly
        $script:timeouts.Count | Should -Be 1
        $script:timeouts[0] | Should -BeLessOrEqual ([timespan]::FromSeconds(8))
    }
}
