using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using Goodnight.Helper;
using LibreHardwareMonitor.Hardware;

ServiceBase.Run(new HelperService(args.FirstOrDefault()));

namespace Goodnight.Helper
{
    /// <summary>Runs as a Windows service. Only the user it was installed for, and Windows itself, may talk to it.</summary>
    public sealed class HelperService(string? userSid) : ServiceBase
    {
        public const string PipeName = "GoodnightPC.Helper";

        private readonly CancellationTokenSource _stop = new();
        private readonly Limits _limits = new(new Machine(), TimeProvider.System);
        private Ram? _ram;
        private Smbus? _bus;
        private Computer? _computer;
        private ISensor? _sensor;
        private Task _work = Task.CompletedTask;

        protected override void OnStart(string[] args)
        {
            try { _limits.Recover(); } catch (Exception e) { EventLog.WriteEntry("Couldn't restore limits: " + e.Message); }
            _work = Task.WhenAll(Task.Run(Serve), Task.Run(Expire));
        }

        protected override void OnStop()
        {
            _stop.Cancel();
            try { _limits.Restore(); } catch (Exception e) { EventLog.WriteEntry("Couldn't restore limits: " + e.Message); }
            _work.Wait(3000);
            _computer?.Close();
            _bus?.Dispose();
        }

        /// <summary>The bus opens on AMD boards only. Anywhere else there is nothing to light.</summary>
        private Ram Memory()
        {
            if (_ram != null) return _ram;
            try { _bus = new Smbus(); }
            catch (Exception e) when (e is InvalidOperationException or DllNotFoundException or FileNotFoundException) { return new Ram(new NoBus(e.Message), Machine.LoadRam, Machine.SaveRam); }
            return _ram = new Ram(_bus, Machine.LoadRam, Machine.SaveRam);
        }

        private double? Cpu()
        {
            if (_computer == null)
            {
                _computer = new Computer { IsCpuEnabled = true };
                _computer.Open();
            }
            foreach (var part in _computer.Hardware) part.Update();
            _sensor ??= _computer.Hardware.SelectMany(h => h.Sensors)
                .Where(s => s.SensorType == SensorType.Temperature).OrderBy(s => Sensors.Rank(s.Name)).FirstOrDefault(s => Sensors.Rank(s.Name) < Sensors.Unusable);
            return _sensor?.Value is { } v and > 0 and < 130 ? v : null;
        }

        private async Task Serve()
        {
            var who = new PipeSecurity();
            who.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
            who.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            if (userSid != null) who.AddAccessRule(new(new SecurityIdentifier(userSid), PipeAccessRights.ReadWrite, AccessControlType.Allow));
            var commands = new Commands(_limits, Cpu, Memory);
            while (!_stop.IsCancellationRequested)
            {
                try
                {
                    await using var pipe = NamedPipeServerStreamAcl.Create(PipeName, PipeDirection.InOut, 1,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 256, 256, who);
                    await pipe.WaitForConnectionAsync(_stop.Token);
                    using var slow = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                    slow.CancelAfter(3000);
                    var buffer = new byte[128];
                    var read = await pipe.ReadAsync(buffer, slow.Token);
                    await pipe.WriteAsync(Encoding.ASCII.GetBytes(commands.Answer(Encoding.ASCII.GetString(buffer, 0, read).Trim())), slow.Token);
                    pipe.WaitForPipeDrain();
                }
                catch (OperationCanceledException) { }
                catch (Exception) { await Task.Delay(500); }
            }
        }

        private async Task Expire()
        {
            for (var round = 1; !_stop.IsCancellationRequested; round++)
            {
                try
                {
                    await Task.Delay(5000, _stop.Token);
                    _limits.ExpireIfQuiet();
                    if (round % 6 == 0) _ram?.KeepPainted();
                }
                catch (OperationCanceledException) { }
                catch (Exception e) { EventLog.WriteEntry("Background check failed: " + e.Message); }
            }
        }
    }
}
