// CompileBuffer.cs
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Compilation;

namespace UnityMCP
{
    public struct CompileError
    {
        public string Message;
        public string File;
        public int    Line;
    }

    [InitializeOnLoad]
    public static class CompileBuffer
    {
        private static readonly object _lock = new object();
        private static readonly List<CompileError> _errors   = new List<CompileError>();
        private static readonly List<CompileError> _warnings = new List<CompileError>();

        static CompileBuffer()
        {
            CompilationPipeline.compilationStarted          += OnCompilationStarted;
            CompilationPipeline.assemblyCompilationFinished += OnAssemblyCompilationFinished;
        }

        private static void OnCompilationStarted(object _)
        {
            lock (_lock) { _errors.Clear(); _warnings.Clear(); }
        }

        private static void OnAssemblyCompilationFinished(string _, CompilerMessage[] messages)
        {
            lock (_lock)
            {
                foreach (var msg in messages)
                {
                    var entry = new CompileError { Message = msg.message, File = msg.file, Line = msg.line };
                    if (msg.type == CompilerMessageType.Error)   _errors.Add(entry);
                    else                                          _warnings.Add(entry);
                }
            }
        }

        /// <summary>
        /// Returns the last known compile state.
        /// MUST be called on the main thread — EditorApplication.isCompiling is not thread-safe.
        /// Call inside MainThreadQueue.Dispatch().
        /// </summary>
        public static (bool isCompiling, List<CompileError> errors, List<CompileError> warnings) GetState()
        {
            lock (_lock)
            {
                return (
                    EditorApplication.isCompiling,
                    new List<CompileError>(_errors),
                    new List<CompileError>(_warnings)
                );
            }
        }
    }
}
