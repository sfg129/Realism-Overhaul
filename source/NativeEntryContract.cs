using System.Diagnostics;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Runtime;

namespace ERRFO;

internal static class NativeEntryContract
{
    // Narrow proof for the tank -> wheel-driver snapshot handoff. Resolve both
    // named methods from live metadata, then inspect original on-disk code so
    // installed detours cannot be mistaken for the native prologue. Only stack
    // setup/register moves may precede the base call; any new work declines.
    internal static bool TankCallsWheelFirst(string path)
    {
        try
        {
            if(!OperatingSystem.IsWindows()||IntPtr.Size!=8)return false;
            var tank=Pointer(typeof(VehicleTank),Il2CppClassPointerStore<VehicleTank>.NativeClassPtr);
            var wheels=Pointer(typeof(VehicleWithWheels),Il2CppClassPointerStore<VehicleWithWheels>.NativeClassPtr);
            using var process=Process.GetCurrentProcess();
            var module=process.Modules.Cast<ProcessModule>().FirstOrDefault(m=>string.Equals(m.ModuleName,"GameAssembly.dll",StringComparison.OrdinalIgnoreCase));
            if(module==null)return false;
            long start=tank.ToInt64()-module.BaseAddress.ToInt64(),target=wheels.ToInt64()-module.BaseAddress.ToInt64();
            if(start<0||target<0||start>module.ModuleMemorySize-16||target>=module.ModuleMemorySize)return false;
            using var stream=File.OpenRead(path);using var pe=new PEReader(stream,PEStreamOptions.LeaveOpen);
            foreach(var section in pe.PEHeaders.SectionHeaders)
            {
                long offset=start-section.VirtualAddress;
                if(offset<0||offset>section.SizeOfRawData-16)continue;
                var code=new byte[16];stream.Position=section.PointerToRawData+offset;
                for(int read=0;read<code.Length;){int n=stream.Read(code,read,code.Length-read);if(n==0)return false;read+=n;}
                return FirstBaseCall(code,start,target);
            }
        }
        catch(Exception error){Compatibility.Error("GroundDriver","native first-call contract",error);}
        return false;
    }
    private static unsafe IntPtr Pointer(Type type,IntPtr klass)
    {
        RuntimeHelpers.RunClassConstructor(type.TypeHandle);
        // Harmony may redirect the generated wrapper's private metadata field
        // to its original-call trampoline. Ask the native class for its method
        // instead; its method pointer still identifies the patched image entry.
        var info=IL2CPP.il2cpp_class_get_method_from_name(klass,"FixedUpdate",0);
        if(info==IntPtr.Zero||IL2CPP.il2cpp_method_get_class(info)!=klass)return IntPtr.Zero;
        return info==IntPtr.Zero?IntPtr.Zero:UnityVersionHandler.Wrap((Il2CppMethodInfo*)info).MethodPointer;
    }
    internal static bool FirstBaseCall(byte[] code,long start,long target)
    {
        // push rbx; sub rsp,shadow+locals; xor edx,edx; mov rbx,rcx; call base.
        // The displacement and stack reservation can change across builds.
        if(code.Length<16||code[0]!=0x40||code[1]!=0x53||code[2]!=0x48||code[3]!=0x83||code[4]!=0xec
            ||code[5]<0x20||code[5]>0x70||(code[5]&15)!=0
            ||code[6]!=0x33||code[7]!=0xd2||code[8]!=0x48||code[9]!=0x8b||code[10]!=0xd9||code[11]!=0xe8)return false;
        return start+16+BitConverter.ToInt32(code,12)==target;
    }
}
