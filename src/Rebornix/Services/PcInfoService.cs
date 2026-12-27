using System.Globalization;
using System.Text;
using System.Text.Json;
using Rebornix.Helpers;

namespace Rebornix.Services;

/// <summary>Bilgisayarın donanım özeti. Seri numarası, MAC adresi ya da ürün anahtarı BİLEREK yok.</summary>
public sealed class PcInfo
{
    public string Maker { get; set; } = "";
    public string Model { get; set; } = "";
    public string BoardMaker { get; set; } = "";
    public string Board { get; set; } = "";
    public string Bios { get; set; } = "";
    public string BiosDate { get; set; } = "";
    public List<string> Processors { get; set; } = [];
    public List<PcMemory> Memory { get; set; } = [];
    public List<PcDevice> Graphics { get; set; } = [];
    public List<PcDisk> Disks { get; set; } = [];
    public List<PcDevice> Network { get; set; } = [];
    public List<PcDevice> Sound { get; set; } = [];
    public List<PcPrinter> Printers { get; set; } = [];
    public string Windows { get; set; } = "";
    public string Build { get; set; } = "";
    public int Language { get; set; }
    /// <summary>Windows anahtarı anakartta kayıtlı mı? Anahtarın kendisi hiç okunup buraya gelmez.</summary>
    public bool KeyInBoard { get; set; }
}

public sealed class PcMemory { public long Bytes { get; set; } public int Speed { get; set; } }
public sealed class PcDisk { public string Name { get; set; } = ""; public long Bytes { get; set; } }

/// <param>Address: ağ yazıcısının adresi ya da paylaşım yolu; USB yazıcıda boş.</param>
public sealed class PcPrinter { public string Name { get; set; } = ""; public string Driver { get; set; } = ""; public string Address { get; set; } = ""; public bool Default { get; set; } }

/// <param>Id: sürücü aramak için donanım kimliği (ör. PCI\VEN_8086&amp;DEV_15F3).</param>
public sealed class PcDevice { public string Name { get; set; } = ""; public string Id { get; set; } = ""; }

/// <summary>
/// "Bu bilgisayarda ne vardı?" sorusunun cevabı: format sonrası bir sürücü eksik kalırsa ya da doğru
/// Windows sürümü seçilecekse gereken bilgiler. Yalnızca okur; yedeğe PC-Info.txt olarak yazılır.
/// </summary>
public static class PcInfoService
{
    public const string FileName = "PC-Info.txt";

    // Anahtar yalnızca var/yok olarak dışarı çıkar. Harici (USB) diskler listeye girmez.
    private const string Script = """
        $ErrorActionPreference='SilentlyContinue'
        function Id($p) { $s = "$p" -split '\\'; if ($s.Count -lt 2) { '' } else { $s[0] + '\' + (($s[1] -split '&' | Select-Object -First 2) -join '&') } }
        $cs = Get-CimInstance Win32_ComputerSystem
        $bb = Get-CimInstance Win32_BaseBoard | Select-Object -First 1
        $bi = Get-CimInstance Win32_BIOS | Select-Object -First 1
        $os = Get-CimInstance Win32_OperatingSystem
        $key = (Get-CimInstance -Query 'SELECT OA3xOriginalProductKey FROM SoftwareLicensingService').OA3xOriginalProductKey
        $ports = @{}
        Get-CimInstance Win32_TCPIPPrinterPort | ForEach-Object { $ports[$_.Name] = $_.HostAddress }
        # PDF, OneNote, faks gibi yazılım yazıcıları listeye girmez: Windows ya da programı onları zaten geri kurar
        $printers = Get-CimInstance Win32_Printer | Where-Object { $_.Network -or $ports.ContainsKey("$($_.PortName)") -or $_.PortName -match '^(USB|WSD|DOT4|LPT\d|IP_)' }
        [ordered]@{
          Maker = "$($cs.Manufacturer)"; Model = "$($cs.Model)"
          BoardMaker = "$($bb.Manufacturer)"; Board = "$($bb.Product)"
          Bios = "$($bi.SMBIOSBIOSVersion)"; BiosDate = $(if ($bi.ReleaseDate) { $bi.ReleaseDate.ToString('yyyy-MM-dd') } else { '' })
          Processors = @(Get-CimInstance Win32_Processor | ForEach-Object { "$($_.Name)" })
          Memory = @(Get-CimInstance Win32_PhysicalMemory | ForEach-Object { @{ Bytes = [long]$_.Capacity; Speed = [int]$_.ConfiguredClockSpeed } })
          Graphics = @(Get-CimInstance Win32_VideoController | Where-Object { $_.PNPDeviceID -like 'PCI\*' } | ForEach-Object { @{ Name = "$($_.Name)"; Id = Id $_.PNPDeviceID } })
          Disks = @(Get-CimInstance Win32_DiskDrive | Where-Object { $_.InterfaceType -ne 'USB' } | Sort-Object Index | ForEach-Object { @{ Name = "$($_.Model)"; Bytes = [long]$_.Size } })
          Network = @(Get-CimInstance Win32_NetworkAdapter -Filter 'PhysicalAdapter=True' | Where-Object { $_.PNPDeviceID -like 'PCI\*' -or $_.PNPDeviceID -like 'USB\*' } | ForEach-Object { @{ Name = "$($_.Name)"; Id = Id $_.PNPDeviceID } })
          Sound = @(Get-CimInstance Win32_SoundDevice | ForEach-Object { @{ Name = "$($_.Name)"; Id = Id $_.PNPDeviceID } })
          Printers = @($printers | ForEach-Object { @{ Name = "$($_.Name)"; Driver = "$($_.DriverName)"; Address = $(if ($_.Network) { "$($_.Name)" } else { "$($ports["$($_.PortName)"])" }); Default = [bool]$_.Default } })
          Windows = "$($os.Caption)"; Build = "$($os.BuildNumber)"; Language = [int]$os.OSLanguage
          KeyInBoard = [bool]$key
        } | ConvertTo-Json -Depth 4 -Compress
        """;

    public static async Task<PcInfo> ReadAsync(CancellationToken ct)
    {
        var r = await ProcessRunner.PowerShellAsync(Script, ct);
        return Parse(r.Output) ?? throw new InvalidOperationException(Loc.Get("Pc_ReadFailed"));
    }

    internal static PcInfo? Parse(string json)
    {
        try { return JsonSerializer.Deserialize<PcInfo>(json); }
        catch (JsonException) { return null; }
    }

    /// <summary>Not Defteri'nde ve telefonda okunabilen düz metin.</summary>
    public static string Format(PcInfo p, DateTime when)
    {
        var sb = new StringBuilder();
        sb.AppendLine(Loc.F("Pc_Header", when.ToString("d", CultureInfo.CurrentCulture)));
        sb.AppendLine();

        Row("Pc_Computer", Join(p.Maker, p.Model));
        Row("Pc_Board", Join(p.BoardMaker, p.Board));
        Row("Pc_Bios", Real(p.BiosDate).Length > 0 ? $"{Real(p.Bios)} ({p.BiosDate})" : Real(p.Bios));
        foreach (var c in p.Processors) Row("Pc_Processor", Squeeze(c));
        Row("Pc_Memory", MemoryText(p.Memory));
        foreach (var g in p.Graphics) Row("Pc_Graphics", Device(g));
        foreach (var d in p.Disks) Row("Pc_Disk", d.Bytes > 0 ? $"{Squeeze(d.Name)}, {DiskSize(d.Bytes)}" : Squeeze(d.Name));
        foreach (var n in p.Network) Row("Pc_Network", Device(n));
        foreach (var s in p.Sound) Row("Pc_Sound", Device(s));
        foreach (var x in p.Printers) Row("Pc_Printer", Printer(x));

        sb.AppendLine();
        Row("Pc_Windows", (Squeeze(p.Windows) + (p.Build.Length > 0 ? $" ({p.Build})" : "")).Trim());
        Row("Pc_Language", LanguageName(p.Language));
        sb.AppendLine();
        sb.AppendLine(Loc.Get(p.KeyInBoard ? "Pc_KeyInBoard" : "Pc_KeyNotInBoard"));
        sb.AppendLine();
        sb.AppendLine(Loc.Get("Pc_MissingDriver"));
        sb.AppendLine();
        sb.AppendLine(Loc.Get("Pc_NoSecrets"));
        return sb.ToString();

        void Row(string key, string value)
        {
            if (value.Length > 0) sb.AppendLine($"{Loc.Get(key)}: {value}");
        }
    }

    public static void Write(BackupLayout layout, string text) =>
        File.WriteAllText(layout.PcInfoFile, text.ReplaceLineEndings("\r\n"), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

    private static string Device(PcDevice d) => d.Id.Length > 0 ? $"{Squeeze(d.Name)} [{d.Id}]" : Squeeze(d.Name);

    private static string Printer(PcPrinter p)
    {
        var parts = new List<string> { Squeeze(p.Name) };
        if (p.Driver.Length > 0 && !p.Driver.Equals(p.Name, StringComparison.OrdinalIgnoreCase)) parts.Add(Squeeze(p.Driver));
        if (p.Address.Length > 0 && p.Address != p.Name) parts.Add(p.Address);
        if (p.Default) parts.Add(Loc.Get("Pc_PrinterDefault"));
        return string.Join(", ", parts);
    }

    private static string Squeeze(string s) => string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Üreticinin doldurmadığı alanları ("To Be Filled By O.E.M." gibi) boş sayar.</summary>
    private static string Real(string s)
    {
        s = Squeeze(s);
        string[] fillers = ["to be filled by o.e.m.", "system manufacturer", "system product name", "default string", "o.e.m.", "not applicable", "n/a", "none"];
        return fillers.Contains(s.ToLowerInvariant()) ? "" : s;
    }

    private static string Join(string maker, string model)
    {
        (maker, model) = (Real(maker), Real(model));
        return model.StartsWith(maker, StringComparison.OrdinalIgnoreCase) ? model : $"{maker} {model}".Trim();
    }

    private static string MemoryText(List<PcMemory> sticks)
    {
        var total = sticks.Sum(m => m.Bytes);
        if (total <= 0) return "";
        static string Gb(long bytes) => $"{bytes / (double)(1L << 30):0.#} GB";
        var parts = sticks.GroupBy(m => m.Bytes).OrderByDescending(g => g.Key).Select(g => $"{g.Count()} × {Gb(g.Key)}");
        var speed = sticks.Where(m => m.Speed > 0).Select(m => m.Speed).DefaultIfEmpty(0).Min();
        return $"{Gb(total)} ({string.Join(" + ", parts)}{(speed > 0 ? $", {speed} MT/s" : "")})";
    }

    /// <summary>Kutunun üstündeki gibi ondalık boyut: 1000 GB = 1 TB.</summary>
    private static string DiskSize(long bytes) => bytes >= 950_000_000_000
        ? $"{(bytes / 1e12).ToString("0.#", CultureInfo.CurrentCulture)} TB"
        : $"{bytes / 1e9:0} GB";

    private static string LanguageName(int lcid)
    {
        if (lcid <= 0) return "";
        try { return CultureInfo.GetCultureInfo(lcid).NativeName; }
        catch (CultureNotFoundException) { return ""; }
    }
}
