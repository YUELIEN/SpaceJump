// RopeBridge: talks to the Bluetooth jump rope (Richlink "ROPE_xxxx") for the game, because the
// Unity player cannot use Windows' Bluetooth API itself. The game starts this program hidden and
// reads its standard output, one line per message:
//
//   S scanning            looking for a rope
//   S connecting <name>   found one, connecting
//   S ready <name>        the rope is reporting its count
//   S lost                the rope went away (asleep, out of range); scanning again
//   S nobluetooth         this PC has no Bluetooth, or it is switched off
//   J <count>             the rope's count went up to <count> (one line per jump)
//
// It stops when its standard input closes (the game has gone) or when it reads "quit".
//
// Which rope: the one named on the command line ("RopeBridge.exe ROPE_1A2B"), and no other.
// With no name it takes the rope with the strongest signal, which is the one held next to the
// PC, and from then on only that one: a neighbour's rope is never picked up when ours drops out.
// Nothing is stored and nothing leaves the PC.
//
// The rope is a serial line over Bluetooth: write "<address>,get cycle,0.5\n" and it answers
// "send,<count>\n" about ten times a second until "<address>,set end\n".
using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Radios;
using Windows.Storage.Streams;

static class Program
{
    static readonly Guid Service = new Guid("524cacc0-3c17-d293-8e48-14fe2e4da212");
    static readonly Guid WriteChar = new Guid("0000d001-0000-1000-8000-00805f9b34fb");
    static readonly Guid NotifyChar = new Guid("0000d002-0000-1000-8000-00805f9b34fb");
    const string NamePrefix = "ROPE_";
    const double SilenceSeconds = 3.0;    // no report for this long: ask again, then give up
    const int ChooseMs = 2500;            // with no rope named: listen this long after the first one is heard, then take the nearest
    static string _want = "";             // the only rope to connect to; empty until one is chosen

    static readonly object Out = new object();
    static readonly CancellationTokenSource Quit = new CancellationTokenSource();

    static void Say(string line)
    {
        lock (Out)
        {
            Console.Out.WriteLine(line);
            Console.Out.Flush();
        }
    }

    static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        if (args.Length > 0 && args[0].StartsWith(NamePrefix, StringComparison.Ordinal)) _want = args[0];
        var stdin = new Thread(() =>
        {
            try
            {
                string line;
                while ((line = Console.In.ReadLine()) != null)
                    if (line.Trim() == "quit") break;
            }
            catch { }
            Quit.Cancel();
        }) { IsBackground = true };
        stdin.Start();

        while (!Quit.IsCancellationRequested)
        {
            try
            {
                if (!await BluetoothOn())
                {
                    Say("S nobluetooth");
                    await Pause(3000);
                    continue;
                }
                Say("S scanning");
                var found = await FindRope();
                if (found == null) continue;
                Say("S connecting " + found.Item2);
                await Session(found.Item1, found.Item2);
            }
            catch (OperationCanceledException) { }
            catch (Exception)
            {
                // Bluetooth throws for many passing reasons (rope asleep, radio busy): start over.
            }
            if (!Quit.IsCancellationRequested)
            {
                Say("S lost");
                await Pause(1000);
            }
        }
        return 0;
    }

    static async Task Pause(int ms)
    {
        try { await Task.Delay(ms, Quit.Token); } catch (OperationCanceledException) { }
    }

    static async Task<bool> BluetoothOn()
    {
        try
        {
            BluetoothAdapter adapter = await BluetoothAdapter.GetDefaultAsync();
            if (adapter == null || !adapter.IsLowEnergySupported) return false;
            Radio radio = await adapter.GetRadioAsync();
            return radio != null && radio.State == RadioState.On;
        }
        catch { return false; }
    }

    static async Task<Tuple<ulong, string>> FindRope()
    {
        var done = new TaskCompletionSource<Tuple<ulong, string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
        var heard = new object();
        Tuple<ulong, string> best = null;
        int bestSignal = int.MinValue;
        bool choosing = false;
        watcher.Received += (w, e) =>
        {
            string name = e.Advertisement.LocalName ?? "";
            if (!name.StartsWith(NamePrefix, StringComparison.Ordinal)) return;
            if (_want.Length > 0)
            {
                if (name == _want) done.TrySetResult(Tuple.Create(e.BluetoothAddress, name));
                return;
            }
            // No rope chosen yet: there may be several switched on. Take the nearest.
            lock (heard)
            {
                if (e.RawSignalStrengthInDBm > bestSignal)
                {
                    bestSignal = e.RawSignalStrengthInDBm;
                    best = Tuple.Create(e.BluetoothAddress, name);
                }
                if (choosing) return;
                choosing = true;
            }
            Task.Delay(ChooseMs).ContinueWith(_ => { lock (heard) done.TrySetResult(best); });
        };
        watcher.Stopped += (w, e) => done.TrySetResult(null);
        watcher.Start();
        try
        {
            using (Quit.Token.Register(() => done.TrySetResult(null)))
            {
                Task first = await Task.WhenAny(done.Task, Task.Delay(20000));
                return first == done.Task ? done.Task.Result : null;   // scan again from scratch every 20 s
            }
        }
        finally
        {
            try { watcher.Stop(); } catch { }
        }
    }

    static string AddressText(ulong address)
    {
        var sb = new StringBuilder(17);
        for (int i = 5; i >= 0; i--)
        {
            sb.Append(((address >> (8 * i)) & 0xff).ToString("X2"));
            if (i > 0) sb.Append(':');
        }
        return sb.ToString();
    }

    static async Task Session(ulong address, string name)
    {
        string mac = AddressText(address);
        BluetoothLEDevice device = await BluetoothLEDevice.FromBluetoothAddressAsync(address);
        if (device == null) return;
        GattDeviceService service = null;
        GattCharacteristic write = null, notify = null;
        var gone = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            GattDeviceServicesResult services = await device.GetGattServicesForUuidAsync(Service, BluetoothCacheMode.Uncached);
            if (services.Status != GattCommunicationStatus.Success || services.Services.Count == 0) return;
            service = services.Services[0];
            write = await Find(service, WriteChar);
            notify = await Find(service, NotifyChar);
            if (write == null || notify == null) return;

            var pending = new StringBuilder();
            int count = -1;
            long lastReport = 0;
            bool ready = false;
            notify.ValueChanged += (c, e) =>
            {
                byte[] bytes = new byte[e.CharacteristicValue.Length];
                DataReader.FromBuffer(e.CharacteristicValue).ReadBytes(bytes);
                lock (pending)
                {
                    pending.Append(Encoding.ASCII.GetString(bytes));
                    int nl;
                    while ((nl = IndexOfNewline(pending)) >= 0)
                    {
                        string line = pending.ToString(0, nl).Trim();
                        pending.Remove(0, nl + 1);
                        if (!line.StartsWith("send,", StringComparison.Ordinal)) continue;
                        if (!int.TryParse(line.Substring(5), out int n)) continue;
                        Interlocked.Exchange(ref lastReport, Environment.TickCount64);
                        if (!ready)
                        {
                            ready = true;
                            _want = name;   // this is our rope from now on
                            Say("S ready " + name);
                        }
                        // One line per jump, also when a report was lost and the count skips ahead.
                        if (count >= 0 && n > count && n - count <= 8)
                            for (int k = count + 1; k <= n; k++) Say("J " + k);
                        count = n;
                    }
                    if (pending.Length > 256) pending.Clear();
                }
            };
            GattCommunicationStatus subscribed = await notify.WriteClientCharacteristicConfigurationDescriptorAsync(
                GattClientCharacteristicConfigurationDescriptorValue.Notify);
            if (subscribed != GattCommunicationStatus.Success) return;
            device.ConnectionStatusChanged += (d, e) =>
            {
                if (d.ConnectionStatus == BluetoothConnectionStatus.Disconnected) gone.TrySetResult(true);
            };

            await Task.Delay(500);
            if (!await Send(write, mac + ",get cycle,0.5\n")) return;
            Interlocked.Exchange(ref lastReport, Environment.TickCount64);

            int asked = 1;
            while (!Quit.IsCancellationRequested && !gone.Task.IsCompleted)
            {
                await Task.WhenAny(gone.Task, Task.Delay(500));
                double silent = (Environment.TickCount64 - Interlocked.Read(ref lastReport)) / 1000.0;
                if (silent < SilenceSeconds) { asked = 1; continue; }
                if (asked >= 3) return;                               // it is not answering: reconnect
                asked++;
                if (!await Send(write, mac + ",get cycle,0.5\n")) return;
                Interlocked.Exchange(ref lastReport, Environment.TickCount64);
            }
            if (Quit.IsCancellationRequested && !gone.Task.IsCompleted)
                await Send(write, mac + ",set end\n");               // leave the rope as the vendor's app does
        }
        finally
        {
            try { if (service != null) service.Dispose(); } catch { }
            try { device.Dispose(); } catch { }
        }
    }

    static int IndexOfNewline(StringBuilder sb)
    {
        for (int i = 0; i < sb.Length; i++) if (sb[i] == '\n') return i;
        return -1;
    }

    static async Task<GattCharacteristic> Find(GattDeviceService service, Guid id)
    {
        GattCharacteristicsResult r = await service.GetCharacteristicsForUuidAsync(id, BluetoothCacheMode.Uncached);
        return r.Status == GattCommunicationStatus.Success && r.Characteristics.Count > 0 ? r.Characteristics[0] : null;
    }

    static async Task<bool> Send(GattCharacteristic write, string text)
    {
        try
        {
            var writer = new DataWriter();
            writer.WriteBytes(Encoding.ASCII.GetBytes(text));
            GattCommunicationStatus status = await write.WriteValueAsync(writer.DetachBuffer(), GattWriteOption.WriteWithResponse);
            return status == GattCommunicationStatus.Success;
        }
        catch { return false; }
    }
}
