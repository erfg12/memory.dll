using System;
using System.IO;
using System.IO.Pipes;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Globalization;
using System.Threading.Tasks;
using System.ComponentModel;
using static Memory.Imps;

namespace Memory
{
    /// <summary>
    /// Memory.dll class. Full documentation at https://github.com/erfg12/memory.dll/wiki
    /// </summary>
    public partial class Mem
    {
        public Proc mProc = new Proc();

        public UIntPtr VirtualQueryEx(IntPtr hProcess, UIntPtr lpAddress, out MEMORY_BASIC_INFORMATION lpBuffer)
        {
            UIntPtr retVal;

            // TODO: Need to change this to only check once.
            if (mProc.Is64Bit || IntPtr.Size == 8)
            {
                // 64 bit
                MEMORY_BASIC_INFORMATION64 tmp64 = new MEMORY_BASIC_INFORMATION64();
                retVal = Native_VirtualQueryEx(hProcess, lpAddress, out tmp64, new UIntPtr((uint)Marshal.SizeOf(tmp64)));

                lpBuffer.BaseAddress = tmp64.BaseAddress;
                lpBuffer.AllocationBase = tmp64.AllocationBase;
                lpBuffer.AllocationProtect = tmp64.AllocationProtect;
                lpBuffer.RegionSize = (long)tmp64.RegionSize;
                lpBuffer.State = tmp64.State;
                lpBuffer.Protect = tmp64.Protect;
                lpBuffer.Type = tmp64.Type;

                return retVal;
            }
            MEMORY_BASIC_INFORMATION32 tmp32 = new MEMORY_BASIC_INFORMATION32();

            retVal = Native_VirtualQueryEx(hProcess, lpAddress, out tmp32, new UIntPtr((uint)Marshal.SizeOf(tmp32)));

            lpBuffer.BaseAddress = tmp32.BaseAddress;
            lpBuffer.AllocationBase = tmp32.AllocationBase;
            lpBuffer.AllocationProtect = tmp32.AllocationProtect;
            lpBuffer.RegionSize = tmp32.RegionSize;
            lpBuffer.State = tmp32.State;
            lpBuffer.Protect = tmp32.Protect;
            lpBuffer.Type = tmp32.Type;

            return retVal;
        }

        /// <summary>
        /// Open the PC game process with all security and access rights.
        /// </summary>
        /// <param name="pid">Use process name or process ID here.</param>
        /// <returns>Process opened successfully or failed.</returns>
        /// <param name="FailReason">Show reason open process fails</param>
        public bool OpenProcess(int pid, out string FailReason)
        {
            /*if (!IsAdmin())
            {
                Debug.WriteLine("WARNING: This program may not be running with raised privileges! Visit https://github.com/erfg12/memory.dll/wiki/Administrative-Privileges");
            }*/

            if (pid <= 0)
            {
                FailReason = "OpenProcess given proc ID 0.";
                Debug.WriteLine("ERROR: OpenProcess given proc ID 0.");
                return false;
            }


            if (mProc.Process != null && mProc.Process.Id == pid)
            {
                FailReason = "mProc.Process is null";
                return true;
            }

            try
            {
                mProc.Process = Process.GetProcessById(pid);

                if (mProc.Process != null && !mProc.Process.Responding)
                {
                    Debug.WriteLine("ERROR: OpenProcess: Process is not responding or null.");
                    FailReason = "Process is not responding or null.";
                    return false;
                }

                mProc.Handle = Imps.OpenProcess(0x1F0FFF, true, pid);

                try
                {
                    Process.EnterDebugMode();
                }
                catch (Win32Exception)
                {
                    //Debug.WriteLine("WARNING: You are not running with raised privileges! Visit https://github.com/erfg12/memory.dll/wiki/Administrative-Privileges"); 
                }

                if (mProc.Handle == IntPtr.Zero)
                {
                    var eCode = Marshal.GetLastWin32Error();
                    Debug.WriteLine("ERROR: OpenProcess has failed opening a handle to the target process (GetLastWin32ErrorCode: " + eCode + ")");
                    Process.LeaveDebugMode();
                    mProc = null;
                    FailReason = "failed opening a handle to the target process(GetLastWin32ErrorCode: " + eCode + ")";
                    return false;
                }

                // Lets set the process to 64bit or not here (cuts down on api calls)
                mProc.Is64Bit = Environment.Is64BitOperatingSystem && (IsWow64Process(mProc.Handle, out bool retVal) && !retVal);

                mProc.MainModule = mProc.Process.MainModule;

                //GetModules();

                Debug.WriteLine("Process #" + mProc.Process + " is now open.");
                FailReason = "";
                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("ERROR: OpenProcess has crashed. " + ex);
                FailReason = "OpenProcess has crashed. " + ex;
                return false;
            }
        }


        /// <summary>
        /// Open the PC game process with all security and access rights.
        /// </summary>
        /// <param name="proc">Use process name or process ID here.</param>
        /// <param name="FailReason">Show reason open process fails</param>
        /// <returns></returns>
        public bool OpenProcess(string proc, out string FailReason)
        {
            return OpenProcess(GetProcIdFromName(proc), out FailReason);
        }

        /// <summary>
        /// Open the PC game process with all security and access rights.
        /// </summary>
        /// <param name="proc">Use process name or process ID here.</param>
        /// <returns></returns>
        public bool OpenProcess(string proc)
        {
            return OpenProcess(GetProcIdFromName(proc), out string FailReason);
        }

        /// <summary>
        /// Open the PC game process with all security and access rights.
        /// </summary>
        /// <param name="pid">Use process name or process ID here.</param>
        /// <returns></returns>
        public bool OpenProcess(int pid)
        {
            return OpenProcess(pid, out string FailReason);
        }

        /// <summary>
        /// Get the process ID number by process name.
        /// </summary>
        /// <param name="name">Example: "eqgame". Use task manager to find the name. Do not include .exe</param>
        /// <returns></returns>
        public int GetProcIdFromName(string name) //new 1.0.2 function
        {
            Process[] processlist = Process.GetProcesses();

            if (name.ToLower().Contains(".exe"))
                name = name.Replace(".exe", "");
            if (name.ToLower().Contains(".bin")) // test
                name = name.Replace(".bin", "");

            foreach (System.Diagnostics.Process theprocess in processlist)
            {
                if (theprocess.ProcessName.Equals(name, StringComparison.CurrentCultureIgnoreCase)) //find (name).exe in the process list (use task manager to find the name)
                    return theprocess.Id;
            }

            return 0; //if we fail to find it
        }



        /// <summary>
        /// Get code. If just the ini file name is given with no path, it will assume the file is next to the executable.
        /// </summary>
        /// <param name="name">label for address or code</param>
        /// <param name="iniFile">path and name of ini file</param>
        /// <returns>code from ini file</returns>
        public string LoadCode(string name, string iniFile)
        {
            StringBuilder returnCode = new StringBuilder(1024);
            uint read_ini_result;

            if (!String.IsNullOrEmpty(iniFile))
            {
                if (File.Exists(iniFile))
                {
                    read_ini_result = GetPrivateProfileString("codes", name, "", returnCode, (uint)returnCode.Capacity, iniFile);
                    //Debug.WriteLine("read_ini_result=" + read_ini_result); number of characters returned
                }
                else
                    Debug.WriteLine("ERROR: ini file \"" + iniFile + "\" not found!");
            }
            else
                returnCode.Append(name);

            return returnCode.ToString();
        }

        private int LoadIntCode(string name, string path)
        {
            try
            {
                return Convert.ToInt32(LoadCode(name, path), 16);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"ERROR: LoadIntCode function crashed! {ex}");
            }
            return 0;
        }

        /// <summary>
        /// Make a named pipe (if not already made) and call to a remote function.
        /// </summary>
        /// <param name="func">remote function to call</param>
        /// <param name="name">name of the thread</param>
        public void ThreadStartClient(string func, string name)
        {
            //ManualResetEvent SyncClientServer = (ManualResetEvent)obj;
            using (NamedPipeClientStream pipeStream = new NamedPipeClientStream(name))
            {
                if (!pipeStream.IsConnected)
                    pipeStream.Connect();

                //MessageBox.Show("[Client] Pipe connection established");
                using (StreamWriter sw = new StreamWriter(pipeStream))
                {
                    if (!sw.AutoFlush)
                        sw.AutoFlush = true;
                    sw.WriteLine(func);
                }
            }
        }



        #region 地址转byte[]
        /// <summary>
        /// 将十六进制地址字符串转换为小端序 byte[]。
        ///
        /// addressSize：
        /// 0 = 根据地址大小自动选择 4 或 8 字节
        /// 4 = 强制返回 4 字节
        /// 8 = 强制返回 8 字节
        /// </summary>
        public static byte[] HexAddressStringToBytes(
            string hexAddress,
            int addressSize = 0)
        {
            if (string.IsNullOrWhiteSpace(hexAddress))
            {
                throw new ArgumentException(
                    "十六进制地址字符串不能为空。",
                    nameof(hexAddress));
            }

            string normalized = NormalizeHexAddress(hexAddress);

            if (!ulong.TryParse(
                    normalized,
                    NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture,
                    out ulong addressValue))
            {
                throw new FormatException(
                    $"“{hexAddress}”不是有效的十六进制地址。");
            }

            return UInt64AddressToBytes(
                addressValue,
                addressSize);
        }

        /// <summary>
        /// 将 UIntPtr 地址转换为小端序 byte[]。
        ///
        /// addressSize：
        /// 0 = 根据地址大小自动选择 4 或 8 字节
        /// 4 = 强制返回 4 字节
        /// 8 = 强制返回 8 字节
        /// </summary>
        public static byte[] UIntPtrToBytes(
            UIntPtr address,
            int addressSize = 0)
        {
            return UInt64AddressToBytes(
                address.ToUInt64(),
                addressSize);
        }

        /// <summary>
        /// 将 ulong 地址转换为小端序 byte[]。
        /// </summary>
        private static byte[] UInt64AddressToBytes(
            ulong address,
            int addressSize)
        {
            if (addressSize != 0 &&
                addressSize != 4 &&
                addressSize != 8)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(addressSize),
                    "地址大小只能是 0、4 或 8。");
            }

            if (addressSize == 0)
            {
                addressSize = address <= uint.MaxValue
                    ? 4
                    : 8;
            }

            byte[] result;

            if (addressSize == 4)
            {
                if (address > uint.MaxValue)
                {
                    throw new OverflowException(
                        $"地址 0x{address:X} 超出了 32 位地址范围。");
                }

                result = BitConverter.GetBytes(
                    (uint)address);
            }
            else
            {
                result = BitConverter.GetBytes(address);
            }

            // 确保结果始终是小端序
            if (!BitConverter.IsLittleEndian)
            {
                Array.Reverse(result);
            }

            return result;
        }

        /// <summary>
        /// 清理地址字符串中的前缀和分隔符。
        /// </summary>
        private static string NormalizeHexAddress(
            string hexAddress)
        {
            string normalized = hexAddress.Trim();

            if (normalized.StartsWith(
                    "0x",
                    StringComparison.OrdinalIgnoreCase))
            {
                normalized = normalized.Substring(2);
            }

            normalized = normalized
                .Replace(" ", string.Empty)
                .Replace("_", string.Empty)
                .Replace("-", string.Empty)
                .Replace(",", string.Empty);

            if (normalized.Length == 0)
            {
                throw new FormatException(
                    "十六进制地址没有有效字符。");
            }

            foreach (char character in normalized)
            {
                if (!Uri.IsHexDigit(character))
                {
                    throw new FormatException(
                        $"字符“{character}”不是有效的十六进制字符。");
                }
            }

            /*
             * 不需要检查字符数量是否为偶数。
             *
             * 例如：
             * 2110763E1C4
             *
             * 会被解析为数值：
             * 0x000002110763E1C4
             */
            return normalized;
        }
        #endregion



        /// <summary>
        /// Convert code from string to real address. If path is not blank, will pull from ini file.
        /// </summary>
        /// <param name="name">label in ini file or code</param>
        /// <param name="path">path to ini file (OPTIONAL)</param>
        /// <param name="size">size of address (default is 8)</param>
        /// <returns></returns>
        public UIntPtr GetCode(string name, string path = "", int size = 8)
        {
            string theCode = "";
            if (mProc == null)
                return UIntPtr.Zero;

            if (mProc.Is64Bit)
            {
                //Debug.WriteLine("Changing to 64bit code...");
                if (size == 8) size = 16; //change to 64bit
                return Get64BitCode(name, path, size); //jump over to 64bit code grab
            }

            if (!String.IsNullOrEmpty(path))
                theCode = LoadCode(name, path);
            else
                theCode = name;

            if (String.IsNullOrEmpty(theCode))
            {
                //Debug.WriteLine("ERROR: LoadCode returned blank. NAME:" + name + " PATH:" + path);
                return UIntPtr.Zero;
            }
            else
            {
                //Debug.WriteLine("Found code=" + theCode + " NAME:" + name + " PATH:" + path);
            }

            // remove spaces
            if (theCode.Contains(" "))
                theCode = theCode.Replace(" ", String.Empty);

            if (!theCode.Contains("+") && !theCode.Contains(","))
            {
                try
                {
                    return new UIntPtr(Convert.ToUInt32(theCode, 16));
                }
                catch
                {
                    Console.WriteLine("Error in GetCode(). Failed to read address " + theCode);
                    return UIntPtr.Zero;
                }
            }

            string newOffsets = theCode;

            if (theCode.Contains("+"))
                newOffsets = theCode.Substring(theCode.IndexOf('+') + 1);

            byte[] memoryAddress = new byte[size];

            if (newOffsets.Contains(','))
            {
                List<int> offsetsList = new List<int>();

                string[] newerOffsets = newOffsets.Split(',');
                foreach (string oldOffsets in newerOffsets)
                {
                    string test = oldOffsets;
                    if (oldOffsets.Contains("0x")) test = oldOffsets.Replace("0x", "");
                    int preParse = 0;
                    if (!oldOffsets.Contains("-"))
                        preParse = Int32.Parse(test, NumberStyles.AllowHexSpecifier);
                    else
                    {
                        test = test.Replace("-", "");
                        preParse = Int32.Parse(test, NumberStyles.AllowHexSpecifier);
                        preParse = preParse * -1;
                    }
                    offsetsList.Add(preParse);
                }
                int[] offsets = offsetsList.ToArray();

                bool mainBase = (theCode.ToLower().Contains("base") || theCode.ToLower().Contains("main")) && !theCode.ToLower().Contains(".dll") && !theCode.ToLower().Contains(".exe");

                if (mainBase)
                    ReadProcessMemory(mProc.Handle, (UIntPtr)((int)mProc.MainModule.BaseAddress + offsets[0]), memoryAddress, (UIntPtr)size, IntPtr.Zero);
                else if (!mainBase && theCode.Contains("+"))
                {
                    string[] moduleName = theCode.Split('+');
                    IntPtr altModule = IntPtr.Zero;
                    if (!moduleName[0].ToLower().Contains(".dll") && !moduleName[0].ToLower().Contains(".exe") && !moduleName[0].ToLower().Contains(".bin"))
                    {
                        string theAddr = moduleName[0];
                        if (theAddr.Contains("0x")) theAddr = theAddr.Replace("0x", "");
                        altModule = (IntPtr)Int32.Parse(theAddr, NumberStyles.HexNumber);
                    }
                    else
                    {
                        try
                        {
                            altModule = GetModuleAddressByName(moduleName[0]);
                        }
                        catch
                        {
                            Debug.WriteLine("Module " + moduleName[0] + " was not found in module list!");
                            //Debug.WriteLine("Modules: " + string.Join(",", mProc.Modules));
                        }
                    }
                    ReadProcessMemory(mProc.Handle, (UIntPtr)((int)altModule + offsets[0]), memoryAddress, (UIntPtr)size, IntPtr.Zero);
                }
                else
                    ReadProcessMemory(mProc.Handle, (UIntPtr)(offsets[0]), memoryAddress, (UIntPtr)size, IntPtr.Zero);

                uint num1 = BitConverter.ToUInt32(memoryAddress, 0); //ToUInt64 causes arithmetic overflow.

                UIntPtr base1 = (UIntPtr)0;

                for (int i = 1; i < offsets.Length; i++)
                {
                    base1 = new UIntPtr(Convert.ToUInt32(num1 + offsets[i]));
                    ReadProcessMemory(mProc.Handle, base1, memoryAddress, (UIntPtr)size, IntPtr.Zero);
                    num1 = BitConverter.ToUInt32(memoryAddress, 0); //ToUInt64 causes arithmetic overflow.
                }
                return base1;
            }
            else // no offsets
            {
                int trueCode = Convert.ToInt32(newOffsets, 16);
                IntPtr altModule = IntPtr.Zero;
                //Debug.WriteLine("newOffsets=" + newOffsets);
                bool mainBase = (theCode.ToLower().Contains("base") || theCode.ToLower().Contains("main")) && !theCode.ToLower().Contains(".dll") && !theCode.ToLower().Contains(".exe");

                if (mainBase)
                    altModule = mProc.MainModule.BaseAddress;
                else if (!mainBase && theCode.Contains("+"))
                {
                    string[] moduleName = theCode.Split('+');
                    if (!moduleName[0].ToLower().Contains(".dll") && !moduleName[0].ToLower().Contains(".exe") && !moduleName[0].ToLower().Contains(".bin"))
                    {
                        string theAddr = moduleName[0];
                        if (theAddr.Contains("0x")) theAddr = theAddr.Replace("0x", "");
                        altModule = (IntPtr)Int32.Parse(theAddr, NumberStyles.HexNumber);
                    }
                    else
                    {
                        try
                        {
                            altModule = GetModuleAddressByName(moduleName[0]);
                        }
                        catch
                        {
                            Debug.WriteLine("Module " + moduleName[0] + " was not found in module list!");
                            //Debug.WriteLine("Modules: " + string.Join(",", mProc.Modules));
                        }
                    }
                }
                else
                    altModule = GetModuleAddressByName(theCode.Split('+')[0]);
                return (UIntPtr)((int)altModule + trueCode);
            }
        }

        /// <summary>
        /// Retrieve mProc.Process module baseaddress by name
        /// </summary>
        /// <param name="name">name of module</param>
        /// <returns></returns>
        public IntPtr GetModuleAddressByName(string name)
        {
            return mProc.Process.Modules.Cast<ProcessModule>().SingleOrDefault(m => string.Equals(m.ModuleName, name, StringComparison.OrdinalIgnoreCase)).BaseAddress;
        }

        /// <summary>
        /// Convert code from string to real address. If path is not blank, will pull from ini file.
        /// </summary>
        /// <param name="name">label in ini file OR code</param>
        /// <param name="path">path to ini file (OPTIONAL)</param>
        /// <param name="size">size of address (default is 16)</param>
        /// <returns></returns>
        public UIntPtr Get64BitCode(string name, string path = "", int size = 16)
        {
            string theCode = "";
            if (!String.IsNullOrEmpty(path))
                theCode = LoadCode(name, path);
            else
                theCode = name;

            if (String.IsNullOrEmpty(theCode))
                return UIntPtr.Zero;

            // remove spaces
            if (theCode.Contains(" "))
                theCode.Replace(" ", String.Empty);

            string newOffsets = theCode;
            if (theCode.Contains("+"))
                newOffsets = theCode.Substring(theCode.IndexOf('+') + 1);

            byte[] memoryAddress = new byte[size];

            if (!theCode.Contains("+") && !theCode.Contains(","))
            {
                try
                {
                    return new UIntPtr(Convert.ToUInt64(theCode, 16));
                }
                catch
                {
                    Console.WriteLine("Error in GetCode(). Failed to read address " + theCode);
                    return UIntPtr.Zero;
                }
            }

            if (newOffsets.Contains(','))
            {
                List<Int64> offsetsList = new List<Int64>();

                string[] newerOffsets = newOffsets.Split(',');
                foreach (string oldOffsets in newerOffsets)
                {
                    string test = oldOffsets;
                    if (oldOffsets.Contains("0x")) test = oldOffsets.Replace("0x", "");
                    Int64 preParse = 0;
                    if (!oldOffsets.Contains("-"))
                        preParse = Int64.Parse(test, NumberStyles.AllowHexSpecifier);
                    else
                    {
                        test = test.Replace("-", "");
                        preParse = Int64.Parse(test, NumberStyles.AllowHexSpecifier);
                        preParse = preParse * -1;
                    }
                    offsetsList.Add(preParse);
                }
                Int64[] offsets = offsetsList.ToArray();

                bool mainBase = (theCode.ToLower().Contains("base") || theCode.ToLower().Contains("main")) && !theCode.ToLower().Contains(".dll") && !theCode.ToLower().Contains(".exe");

                if (mainBase)
                    ReadProcessMemory(mProc.Handle, (UIntPtr)((Int64)mProc.MainModule.BaseAddress + offsets[0]), memoryAddress, (UIntPtr)size, IntPtr.Zero);
                else if (!mainBase && theCode.Contains("+"))
                {
                    string[] moduleName = theCode.Split('+');
                    IntPtr altModule = IntPtr.Zero;
                    if (!moduleName[0].ToLower().Contains(".dll") && !moduleName[0].ToLower().Contains(".exe") && !moduleName[0].ToLower().Contains(".bin"))
                        altModule = (IntPtr)Int64.Parse(moduleName[0], System.Globalization.NumberStyles.HexNumber);
                    else
                    {
                        try
                        {
                            altModule = GetModuleAddressByName(moduleName[0]);
                        }
                        catch
                        {
                            Debug.WriteLine("Module " + moduleName[0] + " was not found in module list!");
                            //Debug.WriteLine("Modules: " + string.Join(",", mProc.Modules));
                        }
                    }
                    ReadProcessMemory(mProc.Handle, (UIntPtr)((Int64)altModule + offsets[0]), memoryAddress, (UIntPtr)size, IntPtr.Zero);
                }
                else // no offsets
                    ReadProcessMemory(mProc.Handle, (UIntPtr)(offsets[0]), memoryAddress, (UIntPtr)size, IntPtr.Zero);

                Int64 num1 = BitConverter.ToInt64(memoryAddress, 0);

                UIntPtr base1 = (UIntPtr)0;

                for (int i = 1; i < offsets.Length; i++)
                {
                    base1 = new UIntPtr(Convert.ToUInt64(num1 + offsets[i]));
                    ReadProcessMemory(mProc.Handle, base1, memoryAddress, (UIntPtr)size, IntPtr.Zero);
                    num1 = BitConverter.ToInt64(memoryAddress, 0);
                }
                return base1;
            }
            else
            {
                Int64 trueCode = Convert.ToInt64(newOffsets, 16);
                IntPtr altModule = IntPtr.Zero;

                bool mainBase = (theCode.ToLower().Contains("base") || theCode.ToLower().Contains("main")) && !theCode.ToLower().Contains(".dll") && !theCode.ToLower().Contains(".exe");

                if (mainBase)
                    altModule = mProc.MainModule.BaseAddress;
                else if (!mainBase && theCode.Contains("+"))
                {
                    string[] moduleName = theCode.Split('+');
                    if (!moduleName[0].ToLower().Contains(".dll") && !moduleName[0].ToLower().Contains(".exe") && !moduleName[0].ToLower().Contains(".bin"))
                    {
                        string theAddr = moduleName[0];
                        if (theAddr.Contains("0x")) theAddr = theAddr.Replace("0x", "");
                        altModule = (IntPtr)Int64.Parse(theAddr, NumberStyles.HexNumber);
                    }
                    else
                    {
                        try
                        {
                            altModule = GetModuleAddressByName(moduleName[0]);
                        }
                        catch
                        {
                            Debug.WriteLine("Module " + moduleName[0] + " was not found in module list!");
                            //Debug.WriteLine("Modules: " + string.Join(",", mProc.Modules));
                        }
                    }
                }
                else
                    altModule = GetModuleAddressByName(theCode.Split('+')[0]);
                return (UIntPtr)((Int64)altModule + trueCode);
            }
        }

        /// <summary>
        /// Close the process when finished.
        /// </summary>
        public void CloseProcess()
        {
            if (mProc.Handle == null)
                return;

            CloseHandle(mProc.Handle);
            mProc = null;
        }

        /// <summary>
        /// Inject a DLL file.
        /// </summary>
        /// <param name="strDllName">path and name of DLL file. Ex: "C:\MyTrainer\inject.dll" or "inject.dll" if the DLL file is in the same directory as the trainer.</param>
        public bool InjectDll(String strDllName)
        {
            IntPtr bytesout;

            if (mProc.Process == null)
            { // check if process is open first
                Debug.WriteLine("Inject failed due to mProc.Process being null. Is the process not open?");
                return false;
            }

            foreach (ProcessModule pm in mProc.Process.Modules)
            {
                if (pm.ModuleName.StartsWith("inject", StringComparison.InvariantCultureIgnoreCase))
                    return false;
            }

            if (!mProc.Process.Responding)
                return false;

            int lenWrite = strDllName.Length + 1;
            UIntPtr allocMem = VirtualAllocEx(mProc.Handle, (UIntPtr)null, (uint)lenWrite, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);

            WriteProcessMemory(mProc.Handle, allocMem, strDllName, (UIntPtr)lenWrite, out bytesout);
            UIntPtr GameProc = GetProcAddress(GetModuleHandle("kernel32.dll"), "LoadLibraryA");

            if (GameProc == null)
                return false;

            IntPtr hThread = CreateRemoteThread(mProc.Handle, (IntPtr)null, 0, GameProc, allocMem, 0, out bytesout);

            int Result = WaitForSingleObject(hThread, 10 * 1000);
            if (Result == 0x00000080L || Result == 0x00000102L)
            {
                if (hThread != null)
                    CloseHandle(hThread);
                return false;
            }
            VirtualFreeEx(mProc.Handle, allocMem, (UIntPtr)0, 0x8000);

            if (hThread != null)
                CloseHandle(hThread);

            return true;
        }

#if WINXP
#else
        /// <summary>
        /// Creates a code cave to write custom opcodes in target process
        /// </summary>
        /// <param name="code">Address to create the trampoline</param>
        /// <param name="newBytes">The opcodes to write in the code cave</param>
        /// <param name="replaceCount">The number of bytes being replaced</param>
        /// <param name="size">size of the allocated region</param>
        /// <param name="file">ini file to look in</param>
        /// <remarks>Please ensure that you use the proper replaceCount
        /// if you replace halfway in an instruction you may cause bad things</remarks>
        /// <returns>UIntPtr to created code cave for use for later deallocation</returns>
        /// 

        private static bool CanUseRelativeJump(
            UIntPtr from,
            UIntPtr to,
            int instructionLength)
        {
            long displacement =
                checked(
                    (long)to.ToUInt64() -
                    (long)from.ToUInt64() -
                    instructionLength);

            return displacement >= int.MinValue &&
                   displacement <= int.MaxValue;
        }

        private static int GetRelativeJumpOffset(
            UIntPtr from,
            UIntPtr to,
            int instructionLength)
        {
            long displacement =
                checked(
                    (long)to.ToUInt64() -
                    (long)from.ToUInt64() -
                    instructionLength);

            if (displacement < int.MinValue ||
                displacement > int.MaxValue)
            {
                throw new InvalidOperationException(
                    "目标地址超出了 E9 相对跳转的 ±2 GB 范围。");
            }

            return (int)displacement;
        }

        private const uint MEM_RELEASE = 0x8000;
        public UIntPtr CreateCodeCave(
            string code,
            byte[] newBytes,
            int replaceCount,
            int size = 0x1000,
            string file = "")
        {
            if (newBytes == null)
            {
                throw new ArgumentNullException(nameof(newBytes));
            }

            if (replaceCount < 5)
            {
                return UIntPtr.Zero;
            }

            if (size <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(size));
            }

            // newBytes 后面还需要一个 5 字节的 E9 跳回原代码
            int requiredSize = checked(newBytes.Length + 5);

            if (size < requiredSize)
            {
                throw new ArgumentException(
                    $"分配大小不足，至少需要 {requiredSize} 字节。",
                    nameof(size));
            }

            UIntPtr address = GetCode(code, file);

            if (address == UIntPtr.Zero)
            {
                return UIntPtr.Zero;
            }

            UIntPtr caveAddress = UIntPtr.Zero;
            UIntPtr preferredAddress = address;

            for (int i = 0; i < 10; i++)
            {
                UIntPtr candidateAddress =
                    FindFreeBlockForRegion(
                        preferredAddress,
                        (uint)size);

                if (candidateAddress != UIntPtr.Zero)
                {
                    UIntPtr allocatedAddress = VirtualAllocEx(
                        mProc.Handle,
                        candidateAddress,
                        (uint)size,
                        MEM_COMMIT | MEM_RESERVE,
                        PAGE_EXECUTE_READWRITE);

                    if (allocatedAddress != UIntPtr.Zero)
                    {
                        /*
                         * 即使找到了并分配成功，也必须确认 E9 相对跳转
                         * 能够到达该地址。
                         */
                        if (CanUseRelativeJump(
                            address,
                            allocatedAddress,
                            instructionLength: 5))
                        {
                            caveAddress = allocatedAddress;
                            break;
                        }

                        // 地址太远，不能使用 E9，释放后继续找
                        VirtualFreeEx(
                            mProc.Handle,
                            allocatedAddress,
                            UIntPtr.Zero,
                            MEM_RELEASE);
                    }
                }

                ulong nextPreferred =
                    preferredAddress.ToUInt64() + 0x10000UL;

                preferredAddress = new UIntPtr(nextPreferred);
            }

            /*
             * 这里不建议盲目让 Windows 随机分配，然后直接用 E9。
             * 随机地址可能超过相对跳转的 ±2 GB 范围。
             */
            if (caveAddress == UIntPtr.Zero)
            {
                return UIntPtr.Zero;
            }

            int nopsNeeded = replaceCount - 5;

            int jumpToCaveOffset = GetRelativeJumpOffset(
                address,
                caveAddress,
                instructionLength: 5);

            byte[] jumpToCaveBytes =
                new byte[5 + nopsNeeded];

            jumpToCaveBytes[0] = 0xE9;

            BitConverter
                .GetBytes(jumpToCaveOffset)
                .CopyTo(jumpToCaveBytes, 1);

            for (int i = 5; i < jumpToCaveBytes.Length; i++)
            {
                jumpToCaveBytes[i] = 0x90;
            }

            byte[] caveBytes =
                new byte[newBytes.Length + 5];

            newBytes.CopyTo(caveBytes, 0);

            UIntPtr jumpBackInstructionAddress =
                new UIntPtr(
                    caveAddress.ToUInt64() +
                    (ulong)newBytes.Length);

            UIntPtr returnAddress =
                new UIntPtr(
                    address.ToUInt64() +
                    (ulong)replaceCount);

            int jumpBackOffset = GetRelativeJumpOffset(
                jumpBackInstructionAddress,
                returnAddress,
                instructionLength: 5);

            caveBytes[newBytes.Length] = 0xE9;

            BitConverter
                .GetBytes(jumpBackOffset)
                .CopyTo(caveBytes, newBytes.Length + 1);

            WriteBytes(caveAddress, caveBytes);
            WriteBytes(address, jumpToCaveBytes);

            return caveAddress;
        }

        private const uint MEM_FREE = 0x10000;

        /// <summary>
        /// 查找目标进程中距离 baseAddress 最近的空闲虚拟地址。
        /// 返回值只是候选地址，仍需使用 VirtualAllocEx 真正分配。
        /// </summary>
        public UIntPtr FindFreeBlockForRegion(
            UIntPtr baseAddress,
            uint size)
        {
            if (baseAddress == UIntPtr.Zero)
            {
                return UIntPtr.Zero;
            }

            if (size == 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(size),
                    "分配大小必须大于 0。");
            }

            if (mProc.Handle == IntPtr.Zero)
            {
                throw new InvalidOperationException(
                    "目标进程句柄无效，请先打开目标进程。");
            }

            GetSystemInfo(out SYSTEM_INFO systemInfo);

            ulong target = baseAddress.ToUInt64();
            ulong requestedSize = size;

            ulong minimumApplicationAddress =
                systemInfo.minimumApplicationAddress.ToUInt64();

            ulong maximumApplicationAddress =
                systemInfo.maximumApplicationAddress.ToUInt64();

            ulong allocationGranularity =
                systemInfo.allocationGranularity;

            if (allocationGranularity == 0)
            {
                throw new InvalidOperationException(
                    "系统分配粒度为 0。");
            }

            /*
             * 32 位目标进程的地址不能超过 0xFFFFFFFF。
             * 如果当前程序是 64 位，GetSystemInfo 返回的最大地址
             * 可能是 64 位进程的最大用户地址，因此需要限制。
             */
            if (!mProc.Is64Bit)
            {
                maximumApplicationAddress =
                    Math.Min(
                        maximumApplicationAddress,
                        uint.MaxValue);
            }

            if (target < minimumApplicationAddress ||
                target > maximumApplicationAddress)
            {
                return UIntPtr.Zero;
            }

            const ulong searchRadius = 0x70000000UL;

            ulong searchStart;
            ulong searchEnd;

            if (mProc.Is64Bit)
            {
                ulong calculatedStart =
                    target >= searchRadius
                        ? target - searchRadius
                        : 0;

                searchStart = Math.Max(
                    calculatedStart,
                    minimumApplicationAddress);

                ulong calculatedEnd =
                    AddSaturating(target, searchRadius);

                searchEnd = Math.Min(
                    calculatedEnd,
                    maximumApplicationAddress);
            }
            else
            {
                /*
                 * 对于 32 位目标进程，直接搜索整个用户地址空间。
                 */
                searchStart = minimumApplicationAddress;
                searchEnd = maximumApplicationAddress;
            }

            ulong bestAddress = 0;
            ulong bestDistance = ulong.MaxValue;

            ulong currentAddress = searchStart;

            while (currentAddress <= searchEnd)
            {
                UIntPtr queryAddress =
                    new UIntPtr(currentAddress);

                UIntPtr queryResult = VirtualQueryEx(
                    mProc.Handle,
                    queryAddress,
                    out MEMORY_BASIC_INFORMATION memoryInfo);

                if (queryResult == UIntPtr.Zero)
                {
                    break;
                }

                ulong regionStart =
                    memoryInfo.BaseAddress.ToUInt64();

                /*
                 * 如果 RegionSize 在结构体中定义为 UIntPtr，
                 * 这种转换方式可以直接使用。
                 */
                ulong regionSize =
                    (ulong)memoryInfo.RegionSize;

                if (regionSize == 0)
                {
                    break;
                }

                ulong regionEndExclusive =
                    AddSaturating(regionStart, regionSize);

                /*
                 * 防止结构体错误、地址溢出或死循环。
                 */
                if (regionEndExclusive <= currentAddress)
                {
                    break;
                }

                if (regionStart > searchEnd)
                {
                    break;
                }

                if (memoryInfo.State == MEM_FREE)
                {
                    /*
                     * 将空闲区域限制在本次搜索范围中。
                     */
                    ulong usableStart =
                        Math.Max(regionStart, searchStart);

                    ulong searchEndExclusive =
                        AddSaturating(searchEnd, 1);

                    ulong usableEndExclusive =
                        Math.Min(
                            regionEndExclusive,
                            searchEndExclusive);

                    if (usableEndExclusive > usableStart)
                    {
                        ulong usableSize =
                            usableEndExclusive - usableStart;

                        if (usableSize >= requestedSize)
                        {
                            /*
                             * 第一个合法的分配粒度对齐地址。
                             */
                            ulong firstAlignedAddress =
                                AlignUp(
                                    usableStart,
                                    allocationGranularity);

                            /*
                             * 候选地址最大只能是：
                             * 区域末尾 - 申请大小。
                             */
                            ulong latestPossibleAddress =
                                usableEndExclusive -
                                requestedSize;

                            ulong lastAlignedAddress =
                                AlignDown(
                                    latestPossibleAddress,
                                    allocationGranularity);

                            if (firstAlignedAddress <=
                                lastAlignedAddress)
                            {
                                ulong candidateAddress =
                                    GetClosestAlignedAddress(
                                        target,
                                        firstAlignedAddress,
                                        lastAlignedAddress,
                                        allocationGranularity);

                                ulong candidateDistance =
                                    AddressDistance(
                                        candidateAddress,
                                        target);

                                if (bestAddress == 0 ||
                                    candidateDistance <
                                    bestDistance)
                                {
                                    bestAddress =
                                        candidateAddress;

                                    bestDistance =
                                        candidateDistance;
                                }
                                else if (
                                    candidateDistance ==
                                    bestDistance &&
                                    candidateAddress <
                                    bestAddress)
                                {
                                    /*
                                     * 距离相等时选择较低的地址。
                                     */
                                    bestAddress =
                                        candidateAddress;
                                }
                            }
                        }
                    }
                }

                /*
                 * VirtualQueryEx 返回的：
                 *
                 * BaseAddress + RegionSize
                 *
                 * 就是下一个区域的起点。
                 * 不要对 RegionSize 再做 allocationGranularity 对齐。
                 */
                currentAddress = regionEndExclusive;
            }

            return bestAddress == 0
                ? UIntPtr.Zero
                : new UIntPtr(bestAddress);
        }

        private static ulong GetClosestAlignedAddress(
            ulong target,
            ulong firstAddress,
            ulong lastAddress,
            ulong alignment)
        {
            if (target <= firstAddress)
            {
                return firstAddress;
            }

            if (target >= lastAddress)
            {
                return lastAddress;
            }

            ulong lowerAddress =
                AlignDown(target, alignment);

            ulong upperAddress =
                AlignUp(target, alignment);

            if (lowerAddress < firstAddress)
            {
                lowerAddress = firstAddress;
            }

            if (lowerAddress > lastAddress)
            {
                lowerAddress = lastAddress;
            }

            if (upperAddress < firstAddress)
            {
                upperAddress = firstAddress;
            }

            if (upperAddress > lastAddress)
            {
                upperAddress = lastAddress;
            }

            ulong lowerDistance =
                AddressDistance(lowerAddress, target);

            ulong upperDistance =
                AddressDistance(upperAddress, target);

            /*
             * 距离相等时优先返回较低地址。
             */
            return lowerDistance <= upperDistance
                ? lowerAddress
                : upperAddress;
        }

        private static ulong AddressDistance(
            ulong address1,
            ulong address2)
        {
            return address1 >= address2
                ? address1 - address2
                : address2 - address1;
        }

        private static ulong AlignDown(
            ulong value,
            ulong alignment)
        {
            if (alignment == 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(alignment));
            }

            return value - value % alignment;
        }

        private static ulong AlignUp(
            ulong value,
            ulong alignment)
        {
            if (alignment == 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(alignment));
            }

            ulong remainder = value % alignment;

            if (remainder == 0)
            {
                return value;
            }

            ulong addition = alignment - remainder;

            return AddSaturating(value, addition);
        }

        private static ulong AddSaturating(
            ulong value,
            ulong addition)
        {
            return value > ulong.MaxValue - addition
                ? ulong.MaxValue
                : value + addition;
        }
#endif

        public static void SuspendProcess(int pid)
        {
            var process = System.Diagnostics.Process.GetProcessById(pid);

            if (process.ProcessName == string.Empty)
                return;

            foreach (ProcessThread pT in process.Threads)
            {
                IntPtr pOpenThread = OpenThread(ThreadAccess.SUSPEND_RESUME, false, (uint)pT.Id);
                if (pOpenThread == IntPtr.Zero)
                    continue;

                SuspendThread(pOpenThread);
                CloseHandle(pOpenThread);
            }
        }

        public static void ResumeProcess(int pid)
        {
            var process = System.Diagnostics.Process.GetProcessById(pid);
            if (process.ProcessName == string.Empty)
                return;

            foreach (ProcessThread pT in process.Threads)
            {
                IntPtr pOpenThread = OpenThread(ThreadAccess.SUSPEND_RESUME, false, (uint)pT.Id);
                if (pOpenThread == IntPtr.Zero)
                    continue;

                var suspendCount = 0;
                do
                {
                    suspendCount = ResumeThread(pOpenThread);
                } while (suspendCount > 0);
                CloseHandle(pOpenThread);
            }
        }

#if WINXP
#else
        async Task PutTaskDelay(int delay)
        {
            await Task.Delay(delay);
        }
#endif

        void AppendAllBytes(string path, byte[] bytes)
        {
            using (var stream = new FileStream(path, FileMode.Append))
            {
                stream.Write(bytes, 0, bytes.Length);
            }
        }

        public byte[] FileToBytes(string path, bool dontDelete = false)
        {
            byte[] newArray = File.ReadAllBytes(path);
            if (!dontDelete)
                File.Delete(path);
            return newArray;
        }

        public string MSize()
        {
            if (mProc.Is64Bit)
                return ("x16");
            else
                return ("x8");
        }

        /// <summary>
        /// Convert a byte array to hex values in a string.
        /// </summary>
        /// <param name="ba">your byte array to convert</param>
        /// <returns></returns>
        public static string ByteArrayToHexString(byte[] ba)
        {
            StringBuilder hex = new StringBuilder(ba.Length * 2);
            int i = 1;
            foreach (byte b in ba)
            {
                if (i == 16)
                {
                    hex.AppendFormat("{0:x2}{1}", b, Environment.NewLine);
                    i = 0;
                }
                else
                    hex.AppendFormat("{0:x2} ", b);
                i++;
            }
            return hex.ToString().ToUpper();
        }

        public static string ByteArrayToString(byte[] ba)
        {
            StringBuilder hex = new StringBuilder(ba.Length * 2);
            foreach (byte b in ba)
            {
                hex.AppendFormat("{0:x2} ", b);
            }
            return hex.ToString();
        }

        public ulong GetMinAddress()
        {
            SYSTEM_INFO SI;
            GetSystemInfo(out SI);
            return (ulong)SI.minimumApplicationAddress;
        }

        /// <summary>
        /// Dump memory page by page to a dump.dmp file. Can be used with Cheat Engine.
        /// </summary>
        public bool DumpMemory(string file = "dump.dmp")
        {
            Debug.Write("[DEBUG] memory dump starting... (" + DateTime.Now.ToString("h:mm:ss tt") + ")" + Environment.NewLine);
            SYSTEM_INFO sys_info = new SYSTEM_INFO();
            GetSystemInfo(out sys_info);

            UIntPtr proc_min_address = sys_info.minimumApplicationAddress;
            UIntPtr proc_max_address = sys_info.maximumApplicationAddress;

            // saving the values as long ints so I won't have to do a lot of casts later
            Int64 proc_min_address_l = (Int64)proc_min_address; //(Int64)procs.MainModule.BaseAddress;
            Int64 proc_max_address_l = (Int64)mProc.Process.VirtualMemorySize64 + proc_min_address_l;

            //int arrLength = 0;
            if (File.Exists(file))
                File.Delete(file);


            MEMORY_BASIC_INFORMATION memInfo = new MEMORY_BASIC_INFORMATION();
            while (proc_min_address_l < proc_max_address_l)
            {
                VirtualQueryEx(mProc.Handle, proc_min_address, out memInfo);
                byte[] buffer = new byte[(Int64)memInfo.RegionSize];
                UIntPtr test = (UIntPtr)((Int64)memInfo.RegionSize);
                UIntPtr test2 = (UIntPtr)((Int64)memInfo.BaseAddress);

                ReadProcessMemory(mProc.Handle, test2, buffer, test, IntPtr.Zero);

                AppendAllBytes(file, buffer); //due to memory limits, we have to dump it then store it in an array.
                //arrLength += buffer.Length;

                proc_min_address_l += (Int64)memInfo.RegionSize;
                proc_min_address = new UIntPtr((ulong)proc_min_address_l);
            }


            Debug.Write("[DEBUG] memory dump completed. Saving dump file to " + file + ". (" + DateTime.Now.ToString("h:mm:ss tt") + ")" + Environment.NewLine);
            return true;
        }

        /// <summary>
        /// get a list of available threads in opened process
        /// </summary>
        public void GetThreads()
        {
            if (mProc.Process == null)
            {
                Debug.WriteLine("mProc.Process is null so GetThreads failed.");
                return;
            }

            foreach (ProcessThread thd in mProc.Process.Threads)
            {
                Debug.WriteLine("ID:" + thd.Id + " State:" + thd.ThreadState + " Address:" + thd.StartAddress + " Priority:" + thd.PriorityLevel);
            }
        }

        /// <summary>
        /// Get thread base address by ID. Provided by github.com/osadrac
        /// </summary>
        /// <param name="threadId"></param>
        /// <returns></returns>
        /// <exception cref="Win32Exception"></exception>
        public static IntPtr GetThreadStartAddress(int threadId)
        {
            var hThread = OpenThread(ThreadAccess.QUERY_INFORMATION, false, (uint)threadId);
            if (hThread == IntPtr.Zero)
                throw new Win32Exception();
            var buf = Marshal.AllocHGlobal(IntPtr.Size);
            try
            {
                var result = Imps.NtQueryInformationThread(hThread,
                                 ThreadInfoClass.ThreadQuerySetWin32StartAddress,
                                 buf, IntPtr.Size, IntPtr.Zero);
                if (result != 0)
                    throw new Win32Exception(string.Format("NtQueryInformationThread failed; NTSTATUS = {0:X8}", result));
                return Marshal.ReadIntPtr(buf);
            }
            finally
            {
                CloseHandle(hThread);
                Marshal.FreeHGlobal(buf);
            }
        }

        /// <summary>
        /// suspend a thread by ID
        /// </summary>
        /// <param name="ThreadID">the thread you wish to suspend by ID</param>
        /// <returns></returns>
        public bool SuspendThreadByID(int ThreadID)
        {
            foreach (ProcessThread thd in mProc.Process.Threads)
            {
                if (thd.Id != ThreadID)
                    continue;
                else
                    Debug.WriteLine("Found thread " + ThreadID);

                IntPtr threadHandle = OpenThread(ThreadAccess.SUSPEND_RESUME, false, (uint)ThreadID);

                if (threadHandle == IntPtr.Zero)
                    break;

                if (SuspendThread(threadHandle) == -1)
                {
                    Debug.WriteLine("Thread failed to suspend");
                    CloseHandle(threadHandle);
                    break;
                }
                else
                {
                    Debug.WriteLine("Thread suspended!");
                    CloseHandle(threadHandle);
                    return true;
                }
            }
            return false;
        }

    }
}
