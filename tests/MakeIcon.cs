using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Collections.Generic;
using CodexTokenMeter;
class MakeIcon {
 static void Main(string[] a) {
  int[] sz={16,20,24,32,40,48,64,96,128,256};
  List<byte[]> images=new List<byte[]>();
  foreach(int s in sz) using(var image=Drawing.AppImage(s))using(var stream=new MemoryStream()){
    image.Save(stream,ImageFormat.Png);images.Add(stream.ToArray());
  }
  using(var writer=new BinaryWriter(File.Create(a[0]))){
   writer.Write((ushort)0);writer.Write((ushort)1);writer.Write((ushort)sz.Length);
   int offset=6+16*sz.Length;
   for(int i=0;i<sz.Length;i++){
     writer.Write((byte)sz[i]);writer.Write((byte)sz[i]);writer.Write((ushort)0);
     writer.Write((ushort)1);writer.Write((ushort)32);writer.Write(images[i].Length);writer.Write(offset);offset+=images[i].Length;
   }
   foreach(var b in images)writer.Write(b);
  }
 }
}
