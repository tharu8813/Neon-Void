using System;
using System.IO;
using NeonVoid.Presentation;
using UnityEngine;

namespace NeonVoid.Progression.Save
{
    /// <summary>Independent global file; never rewrites the version-2 keyboard/audio document.</summary>
    public sealed class GraphicsSettingsStore
    {
        private readonly ISaveFileSystem _files;
        private readonly string _directory;
        public string Path { get; }
        public GraphicsOptions Current { get; private set; } = new GraphicsOptions();
        public string Detail { get; private set; } = "";

        public GraphicsSettingsStore(ISaveFileSystem files, string directory)
        {
            _files=files ?? throw new ArgumentNullException(nameof(files));
            _directory=directory ?? throw new ArgumentNullException(nameof(directory));
            Path=System.IO.Path.Combine(directory,"graphics-settings.json");
        }

        public bool Open()
        {
            Current=new GraphicsOptions();
            Detail="";
            try
            {
                if(!_files.Exists(Path)) return true;
                var parsed=Parse(_files.ReadAllText(Path));
                if(parsed==null) { Detail="그래픽 설정 검증 실패 · 원본 유지"; return false; }
                Current=parsed;
                return true;
            }
            catch(Exception e) { Detail=e.Message; return false; }
        }

        public bool Save(GraphicsOptions options,out string detail)
        {
            detail="";
            if(options==null || !options.Valid) { detail="잘못된 그래픽 설정"; return false; }
            var next=options.Copy();
            next.checksum="";
            next.checksum=SaveChecksum.Of(JsonUtility.ToJson(next));
            string temp=Path+".tmp";
            try
            {
                _files.EnsureDirectory(_directory);
                _files.Delete(temp);
                _files.WriteAllText(temp,JsonUtility.ToJson(next));
                if(Parse(_files.ReadAllText(temp))==null) throw new InvalidOperationException("임시 설정 검증 실패");
                _files.Replace(temp,Path,Path+".bak");
                Current=next;
                return true;
            }
            catch(Exception e)
            {
                detail=e.Message;
                try { _files.Delete(temp); } catch { }
                return false;
            }
        }

        public static GraphicsOptions Parse(string text)
        {
            if(string.IsNullOrWhiteSpace(text)) return null;
            try
            {
                var options=JsonUtility.FromJson<GraphicsOptions>(text);
                if(options==null || !options.Valid) return null;
                string checksum=options.checksum;
                options.checksum="";
                if(!SaveChecksum.Matches(checksum,SaveChecksum.Of(JsonUtility.ToJson(options)))) return null;
                options.checksum=checksum;
                return options;
            }
            catch { return null; }
        }
    }
}
