import build as b
import subprocess
f=b.HERE
o=b.out/'check.exe'
b.compile([f/n for n in ['BalanceTests.cs','GuardTargetTests.cs','CycloneStagesTests.cs','QuickRecoveryTests.cs','FourthAimTests.cs','ThirdContactTests.cs','FeelOptionsTests.cs','FlightOptionsTests.cs','Tests.cs','ForecastTests.cs','HandlingTests.cs','MotionTests.cs','TraceStoreTests.cs',*b.files]],o,extra=[b.bep/'core/Mono.Cecil.dll'],options=['-target:exe'])
subprocess.run([str(o),str(b.game)],check=True,cwd=b.out)
# The game's HealthManager uses default interface methods, so run its IL
# check separately on CoreCLR. Other tests target the existing Windows CLR.
(o.parent/'check.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"net8.0","rollForward":"LatestMajor","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}',encoding="ascii")
subprocess.run(["dotnet",str(o),str(b.game),"--dive-il"],check=True,cwd=b.out)
