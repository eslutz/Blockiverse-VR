# Compare the PNG files that two folders share. Usage: compare-images.ps1 <folder> <folder>
param($A,$B)
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing.Common,System.Drawing.Primitives,System.Private.Windows.GdiPlus,System.Private.Windows.Core -TypeDefinition @"
using System; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices;
public static class ImgD { static byte[] R(string p,out int w,out int h){ using(var b=new Bitmap(p)){w=b.Width;h=b.Height;var d=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);var x=new byte[d.Stride*h];Marshal.Copy(d.Scan0,x,0,x.Length);b.UnlockBits(d);return x;}}
public static string Go(string p,string q){int w,h,w2,h2;var x=R(p,out w,out h);var y=R(q,out w2,out h2);if(w!=w2||h!=h2)return "shape";int m=0,n=0;for(int i=0;i<x.Length;i++){int e=Math.Abs(x[i]-y[i]);if(e>m)m=e;if(e>2)n++;}return m+" "+(100.0*n/x.Length).ToString("F3");}}
"@
$same=0;$rows=@();$n=0
Get-ChildItem $A -Filter *.png | ForEach-Object { $q=Join-Path $B $_.Name; if(Test-Path $q){ $n++; $r=[ImgD]::Go($_.FullName,$q); if($r.StartsWith('0 ')){$same++}else{$rows+=[pscustomobject]@{Max=$r.Split(' ')[0] -as [int];Pct=$r;Name=$_.Name}} } }
"$n compared, $same identical"; $rows | Sort-Object Max -Descending | Select-Object -First 15 | Format-Table -Auto
