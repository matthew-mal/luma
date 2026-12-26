// Release maintainer only. Run under the original Windows account. No private-key export.
using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;

class SignRelease
{
    const string Name="matthew-mal.luma.release.2026";
    static int Main(string[] args)
    {
        if(args.Length==1 && args[0]=="--init")
        {
            if(!CngKey.Exists(Name))
            {
                var options=new CngKeyCreationParameters { KeyUsage=CngKeyUsages.Signing, ExportPolicy=CngExportPolicies.None };
                options.Parameters.Add(new CngProperty("Length",BitConverter.GetBytes(3072),CngPropertyOptions.None));
                using (var created=CngKey.Create(CngAlgorithm.Rsa,Name,options)) {}
            }
            using(var key=CngKey.Open(Name))
                Console.WriteLine(Convert.ToBase64String(key.Export(CngKeyBlobFormat.GenericPublicBlob)));
            return 0;
        }
        if(args.Length!=2) return 1;
        string folder=args[0];
        var version=Version.Parse(args[1]);
        string exe=Path.Combine(folder,"Luma.exe");
        if (System.Reflection.AssemblyName.GetAssemblyName(exe).Version!=new Version(version.ToString(3)+".0")) return 2;
        var sums=File.ReadAllText(Path.Combine(folder,"SHA256SUMS.txt"),Encoding.ASCII);
        using(var hash=SHA256.Create())
            foreach(string name in new[]{"Luma.exe","Luma-Setup.exe"})
            {
                string actual=BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(Path.Combine(folder,name)))).Replace("-","").ToLowerInvariant();
                if(!sums.Contains(actual+"  "+name)) return 3;
            }
        using(var key=CngKey.Open(Name))
        using(var rsa=new RSACng(key))
        {
            var bytes=Encoding.ASCII.GetBytes("Luma v"+version.ToString(3)+"\n"+sums);
            var signature=rsa.SignData(bytes,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
            File.WriteAllBytes(Path.Combine(folder,"SHA256SUMS.sig"),signature);
        }
        return 0;
    }
}
