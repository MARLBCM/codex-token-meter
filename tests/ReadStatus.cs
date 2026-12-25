using System;
using System.IO.MemoryMappedFiles;
using System.Text;
class ReadStatus {
 static int Main() {
   try {
    using(var map=MemoryMappedFile.OpenExisting(@"Local\CodexTokenMeter.Desktop.v1.Summary",MemoryMappedFileRights.Read))
    using(var reader=map.CreateViewAccessor(0,4096,MemoryMappedFileAccess.Read)){
       int size=reader.ReadInt32(0);if(size>0&&size<4092){byte[] data=new byte[size];reader.ReadArray(4,data,0,size);Console.WriteLine(Encoding.UTF8.GetString(data));}
    }return 0;
   } catch(Exception e){Console.WriteLine(e.GetType().Name);return 1;}
 }
}
