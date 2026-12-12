using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

internal sealed class EstadoSistema
{
    internal sealed class Lectura
    {
        internal int? Bateria;
        internal bool Conectada;
        internal int? SegundosBateria;
        internal int? Cpu;
        internal ulong RamTotal;
        internal ulong RamUsada;
        internal string Unidad;
        internal long DiscoTotal;
        internal long DiscoLibre;
        internal string Red;
        internal double? Descarga;
        internal double? Subida;
        internal bool CpuAppsDisponible;
        internal List<Aplicacion> Aplicaciones = new List<Aplicacion>();
    }

    internal sealed class Aplicacion
    {
        internal string Nombre;
        internal double Cpu;
        internal long Memoria;
    }

    private readonly Stopwatch reloj = Stopwatch.StartNew();
    private Tiempos? cpuAnterior;
    private Dictionary<string, Trafico> redAnterior = new Dictionary<string, Trafico>();
    private Dictionary<int, Proceso> procesosAnteriores = new Dictionary<int, Proceso>();
    private double? horaRed;
    private double? horaProcesos;

    internal Lectura Leer(bool detalles)
    {
        var lectura = new Lectura();
        Energia energia;
        if (GetSystemPowerStatus(out energia))
        {
            lectura.Conectada = energia.Fuente == 1;
            if ((energia.Estado & 128) == 0 && energia.Porcentaje <= 100)
                lectura.Bateria = energia.Porcentaje;
            if (energia.Restante > 0)
                lectura.SegundosBateria = energia.Restante;
        }

        var memoria = new Memoria { Tamano = (uint)Marshal.SizeOf(typeof(Memoria)) };
        if (GlobalMemoryStatusEx(ref memoria))
        {
            lectura.RamTotal = memoria.Total;
            lectura.RamUsada = memoria.Total - memoria.Disponible;
        }

        Tiempos cpu;
        if (GetSystemTimes(out cpu.Inactivo, out cpu.Nucleo, out cpu.Usuario))
        {
            if (cpuAnterior.HasValue)
            {
                var anterior = cpuAnterior.Value;
                ulong total = cpu.Nucleo - anterior.Nucleo + cpu.Usuario - anterior.Usuario;
                ulong inactivo = cpu.Inactivo - anterior.Inactivo;
                if (total > 0 && inactivo <= total)
                    lectura.Cpu = (int)Math.Round(100.0 * (total - inactivo) / total);
            }
            cpuAnterior = cpu;
        }

        if (detalles)
        {
            LeerDisco(lectura);
            LeerRed(lectura);
            LeerAplicaciones(lectura);
        }
        else
        {
            horaRed = null;
            horaProcesos = null;
            redAnterior.Clear();
            procesosAnteriores.Clear();
        }
        return lectura;
    }

    private static void LeerDisco(Lectura lectura)
    {
        try
        {
            var unidad = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
            lectura.Unidad = unidad.Name.TrimEnd('\\');
            lectura.DiscoTotal = unidad.TotalSize;
            lectura.DiscoLibre = unidad.AvailableFreeSpace;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void LeerRed(Lectura lectura)
    {
        NetworkInterface[] interfaces;
        try { interfaces = NetworkInterface.GetAllNetworkInterfaces(); }
        catch (NetworkInformationException) { return; }

        var actual = new Dictionary<string, Trafico>();
        var conexiones = new HashSet<string>();
        bool conectada = false;
        foreach (var adaptador in interfaces)
        {
            if (adaptador.OperationalStatus != OperationalStatus.Up ||
                adaptador.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                adaptador.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                continue;

            try
            {
                var ip = adaptador.GetIPProperties();
                if (!ip.GatewayAddresses.Any()) continue;
                conectada = true;
                var tipo = adaptador.NetworkInterfaceType;
                conexiones.Add(tipo == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" :
                    tipo == NetworkInterfaceType.Ethernet || tipo == NetworkInterfaceType.GigabitEthernet
                    ? "Ethernet" : "Conectada");
                var datos = adaptador.GetIPStatistics();
                actual[adaptador.Id] = new Trafico { Recibidos = datos.BytesReceived, Enviados = datos.BytesSent };
            }
            catch (NetworkInformationException) { }
        }

        double ahora = reloj.Elapsed.TotalSeconds;
        lectura.Red = conectada ? string.Join(" + ", conexiones.OrderBy(nombre => nombre)) : "Sin conexión";
        if (horaRed.HasValue && ahora > horaRed.Value)
        {
            long recibidos = 0, enviados = 0;
            bool hayMuestra = false;
            foreach (var par in actual)
            {
                Trafico previo;
                if (!redAnterior.TryGetValue(par.Key, out previo) ||
                    par.Value.Recibidos < previo.Recibidos || par.Value.Enviados < previo.Enviados)
                    continue;
                recibidos += par.Value.Recibidos - previo.Recibidos;
                enviados += par.Value.Enviados - previo.Enviados;
                hayMuestra = true;
            }
            if (hayMuestra)
            {
                lectura.Descarga = recibidos / (ahora - horaRed.Value);
                lectura.Subida = enviados / (ahora - horaRed.Value);
            }
        }
        redAnterior = actual;
        horaRed = ahora;
    }

    private void LeerAplicaciones(Lectura lectura)
    {
        double ahora = reloj.Elapsed.TotalSeconds;
        double segundos = horaProcesos.HasValue ? ahora - horaProcesos.Value : 0;
        var actuales = new Dictionary<int, Proceso>();
        var apps = new Dictionary<string, Aplicacion>(StringComparer.OrdinalIgnoreCase);
        foreach (var proceso in Process.GetProcesses())
        {
            using (proceso)
            {
                if (proceso.Id <= 4) continue;
                try
                {
                    string nombre = proceso.ProcessName;
                    long memoria = proceso.WorkingSet64;
                    double cpu = 0;
                    try
                    {
                        var actual = new Proceso {
                            Inicio = proceso.StartTime,
                            Cpu = proceso.TotalProcessorTime.TotalSeconds
                        };
                        Proceso previo;
                        if (segundos > 0 && procesosAnteriores.TryGetValue(proceso.Id, out previo) &&
                            actual.Inicio == previo.Inicio && actual.Cpu >= previo.Cpu)
                        {
                            cpu = (actual.Cpu - previo.Cpu) * 100 / (segundos * Environment.ProcessorCount);
                            lectura.CpuAppsDisponible = true;
                        }
                        actuales[proceso.Id] = actual;
                    }
                    catch (Win32Exception) { }
                    catch (InvalidOperationException) { }

                    Aplicacion app;
                    if (!apps.TryGetValue(nombre, out app))
                    {
                        app = new Aplicacion { Nombre = nombre };
                        apps.Add(nombre, app);
                    }
                    app.Cpu += cpu;
                    app.Memoria += memoria;
                }
                catch (Win32Exception) { }
                catch (InvalidOperationException) { }
            }
        }
        lectura.Aplicaciones.AddRange(apps.Values);
        procesosAnteriores = actuales;
        horaProcesos = ahora;
    }

    private struct Tiempos { internal ulong Inactivo, Nucleo, Usuario; }
    private struct Trafico { internal long Recibidos, Enviados; }
    private struct Proceso { internal DateTime Inicio; internal double Cpu; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Energia
    {
        internal byte Fuente, Estado, Porcentaje, Ahorro;
        internal int Restante, DuracionCompleta;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Memoria
    {
        internal uint Tamano, Carga;
        internal ulong Total, Disponible, Paginacion, PaginacionDisponible;
        internal ulong Virtual, VirtualDisponible, VirtualExtendida;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out Energia energia);
    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref Memoria memoria);
    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out ulong inactivo, out ulong nucleo, out ulong usuario);
}
