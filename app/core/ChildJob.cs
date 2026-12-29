using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace Nest {
    // Own one redirected helper for the duration of a single operation. The
    // caller owns Process; disposing this job ends the child before the pipes close.
    internal sealed class ChildJob : IDisposable {
        [StructLayout(LayoutKind.Sequential)]
        struct BasicLimits{
            public long ProcessTime,JobTime;
            public uint Flags;
            public UIntPtr MinWorkingSet,MaxWorkingSet;
            public uint ProcessCount;
            public UIntPtr Affinity;
            public uint Priority,Scheduling;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct ExtendedLimits{
            public BasicLimits Limits;
            public ulong ReadOps,WriteOps,OtherOps,ReadBytes,WriteBytes,OtherBytes;
            public UIntPtr ProcessMemory,JobMemory,PeakProcessMemory,PeakJobMemory;
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern SafeFileHandle CreateJobObject(IntPtr attributes,string name);
        [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(SafeFileHandle job,int kind,ref ExtendedLimits limits,int size);
        [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(SafeFileHandle job,IntPtr child);
        readonly SafeFileHandle job;
        readonly Process child;
        internal ChildJob(Process process){
            job=CreateJobObject(IntPtr.Zero,null);
            try{
                var limits=new ExtendedLimits();
                limits.Limits.Flags=0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
                if(job.IsInvalid||!SetInformationJobObject(job,9,ref limits,Marshal.SizeOf(limits)))
                    throw new IOException("Cannot create a private job");
                if(!process.Start())throw new IOException();
                child=process;
                if(!AssignProcessToJobObject(job,process.Handle))throw new IOException("Cannot bind helper");
            }catch{
                Dispose();
                throw;
            }
        }
        // The normal wait still reports errors to the caller. A task that faults
        // after its deadline (broken pipe during shutdown) also needs an observer.
        internal static T Observe<T>(T pending) where T:Task {
            pending.ContinueWith(t=>t.Exception.Handle(error=>true),CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted|TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
            return pending;
        }
        public void Dispose(){
            if(job.IsClosed)return;
            job.Dispose();
            if(child==null)return;
            try{
                if(!child.WaitForExit(100)){
                    // Fallback if a process started but assignment to the job failed.
                    child.Kill();
                    child.WaitForExit(300);
                }
            }catch(InvalidOperationException){} // Already exited.
             catch(Win32Exception){} // The process may exit while Kill opens its handle.
        }
    }
}
