using System.Text.Json;
using OpenEtrm.Api;

// The hosted page assistant's installation contract and session binding (docs/ai-assistant.md §11): host.json names both
// credential key files, and an application session belongs to the sign-in session it was opened under.
static class HostedConfigurationChecks
{
    public static void Run()
    {
        PageSessionChecks.Run();
        var root=Directory.CreateTempSubdirectory("openetrm-hosted-configuration-");
        try
        {
            string At(string name)=>Path.Combine(root.FullName,name);
            var complete=new Dictionary<string,object>{["installationId"]=Guid.NewGuid(),["publicOrigin"]="https://pilot.synthetic.invalid",
                ["stateDirectory"]=At("state"),["webDirectory"]=At("web"),["manifestDirectory"]=At("private"),
                ["runtimeConnectionFile"]=At("private/runtime.connection"),["authenticatorConnectionFile"]=At("private/authenticator.connection"),
                ["listenPort"]=8080,["trustedProxyNetwork"]="127.0.0.1/32",["protectionCertificateFile"]=At("private/protection.pfx"),
                ["credentialKeyFile"]=At("private/credential.key"),["credentialRetryKeyFile"]=At("private/credential-retry.key"),
                ["limits"]=JsonSerializer.Deserialize<JsonElement>(File.ReadAllText("deploy/process-limits.example.json"))};
            HostedConfiguration Read(Dictionary<string,object> values)
            {
                var file=At("host.json");
                File.WriteAllText(file,JsonSerializer.Serialize(values));
                return HostedConfiguration.Read(file);
            }
            var read=Read(complete);
            var smaller=read.Limits with{PreviewRecipeSampleReferences=17};
            smaller.Validate();
            Require(smaller.RecipePreviewBudget==17&&smaller.Digest!=read.Limits.Digest,"selected preview budget is explicit in process identity");
            var legacy=read.Limits with{Implementation="bounded_process_limits_v1",PreviewRecipeSampleReferences=null};
            legacy.Validate();
            Require(legacy.RecipePreviewBudget==read.Limits.RecipePreviewBudget,"legacy limits retain their versioned recipe admission");
            foreach(var bad in new[]{read.Limits with{PreviewRecipeSampleReferences=null},read.Limits with{PreviewRecipeSampleReferences=0},
                read.Limits with{PreviewRecipeSampleReferences=read.Limits.RecipePreviewBudget+1},legacy with{PreviewRecipeSampleReferences=17}})
            {
                try{bad.Validate();throw new Exception("Invalid recipe preparation budget was accepted.");}
                catch(InvalidOperationException){}
            }
            var selected=read.Limits with {RequestSeconds=6,ExtendedRequestSeconds=11,ResponseGraceSeconds=3,PageSessions=8};
            selected.Validate();
            Require(JsonSerializer.SerializeToElement(selected.RequestDeadlines).GetProperty("normalMilliseconds").GetInt32()==9000
                &&JsonSerializer.SerializeToElement(selected.RequestDeadlines).GetProperty("extendedMilliseconds").GetInt32()==14000
                &&selected.Digest!=read.Limits.Digest,"client budgets and process identity derive from the selected configuration");
            Require(JsonSerializer.SerializeToElement(selected.RequestDeadlines).GetProperty("blotterStreamMilliseconds").GetInt32()==63000,
                "the initial Blotter stream has a sixty-second read budget plus the selected response grace");
            var gatewayLimit=System.Text.RegularExpressions.Regex.Match(File.ReadAllText("tools/gateway_configuration.py"),@"(?m)^BLOTTER_READ_SECONDS = (\d+)$");
            Require(gatewayLimit.Success&&int.Parse(gatewayLimit.Groups[1].Value)==BlotterStreamWriter.ReadLimit.TotalSeconds,
                "the hosted gateway must allow the stream's entire managed read budget before adding response grace");
            // The longest budgets a host may select (D458): 29 s ordinary and 35 s extended, each with its response grace.
            var longest=read.Limits with{RequestSeconds=29,ExtendedRequestSeconds=35,ResponseGraceSeconds=5};
            longest.Validate();
            Require(JsonSerializer.SerializeToElement(longest.RequestDeadlines).GetProperty("normalMilliseconds").GetInt32()==34000
                &&JsonSerializer.SerializeToElement(longest.RequestDeadlines).GetProperty("extendedMilliseconds").GetInt32()==40000,
                "the longest selectable request budgets reach the client with their response grace");
            // Refusals include an ordinary limit at the assistant's admission deadline, which an ask's request must end before.
            foreach(var invalid in new[]{read.Limits with{RequestSeconds=0},read.Limits with{RequestBytes=32769},
                read.Limits with{PasswordHashers=5},read.Limits with{AgentConnections=4},read.Limits with{ExtendedRequestSeconds=14},
                read.Limits with{IntervalRevisionBytes=1024},longest with{RequestSeconds=RuntimeSet.AdmissionSeconds},
                longest with{ExtendedRequestSeconds=36}})
            {
                try{invalid.Validate();throw new Exception("An incomplete or incompatible process budget was accepted.");}
                catch(InvalidOperationException){}
            }
            // Bootstrap precedes the served budgets, so the page's fixed startup wait must outlast the longest ordinary budget
            // the API accepts, found here by asking the API rather than restating its ceilings.
            static bool Accepted(ProcessLimits limits){try{limits.Validate();return true;}catch(InvalidOperationException){return false;}}
            static int Largest(Func<int,ProcessLimits> select){var n=1;while(n<3600&&Accepted(select(n+1)))n++;return n;}
            var ordinary=Largest(n=>read.Limits with{RequestSeconds=n,ExtendedRequestSeconds=n});
            var grace=Largest(n=>read.Limits with{ResponseGraceSeconds=n});
            var guard=System.Text.RegularExpressions.Regex.Match(File.ReadAllText("web/src/request-deadline.ts"),@"\bstartupMilliseconds=(\d+);");
            Require(guard.Success,"the page states its startup wait as startupMilliseconds in web/src/request-deadline.ts");
            Require(int.Parse(guard.Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture)>=(ordinary+grace)*1000,
                $"the page's startup wait outlasts the longest ordinary budget the API accepts, {(ordinary+grace)*1000} ms");
            Refused(()=>Read(new(complete){["limits"]=null!}),"missing process limits");
            var connectionFile=At("private/database.connection");Directory.CreateDirectory(Path.GetDirectoryName(connectionFile)!);
            File.WriteAllText(connectionFile,"Host=database.synthetic.invalid;Database=synthetic;Username=application;Timeout=2;Command Timeout=3;Maximum Pool Size=4");
            var connection=HostedConfiguration.Connection(connectionFile);
            Require(connection.Timeout==2&&connection.CommandTimeout==3&&connection.MaxPoolSize==4,
                "explicit database budgets must be honored rather than replaced by operating literals");
            Require(read.CredentialKeyFile==At("private/credential.key")&&read.CredentialRetryKeyFile==At("private/credential-retry.key"),
                "a hosted configuration names both credential key files");
            foreach(var key in new[]{"credentialKeyFile","credentialRetryKeyFile"})
            {
                // A configuration from before the page assistant ran hosted names neither file, so the refusal names both.
                Refused(()=>Read(complete.Where(p=>p.Key!=key).ToDictionary()),$"a hosted configuration without {key}","credentialKeyFile and credentialRetryKeyFile");
                Refused(()=>Read(new(complete){[key]="private/credential.key"}),$"a relative {key}");
                Refused(()=>Read(new(complete){[key]=At("web/credential.key")}),$"a {key} among the served assets");
            }
            // One file as both keys would make the retry key the key-encryption key (§5.2).
            Refused(()=>Read(new(complete){["credentialRetryKeyFile"]=At("private/../private/credential.key")}),"one file as both credential keys","two different files");
            Console.WriteLine("PASS hosted configuration requires two different credential key files, at absolute paths outside the served assets, and names them when absent");
        }
        finally{root.Delete(true);}

        var manifest=new PreviewManifest("hosted-pilot",Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),[],null,FuturesConvention:"contract_lot_execution_pnl_v2");
        var digest=HostedAccess.TokenDigest(HostedAccess.NewToken());
        var signIn=new HostedSignIn(digest,DateTimeOffset.UtcNow.AddMinutes(12));
        var bound=new PreviewSession(manifest,signIn);
        Require(bound.Digest==digest&&bound.Ends==signIn.Ends,"an application session names itself by its sign-in session's digest and ends with it");
        var later=new PreviewSession(manifest,signIn with{Ends=DateTimeOffset.UtcNow.AddHours(2)});
        Require(later.Ends>later.Created+PreviewSession.Lifetime,"a hosted page uses the sign-in row’s authoritative expiry without a separate duration policy");
        var (preview,other)=(new PreviewSession(manifest),new PreviewSession(manifest));
        Require(preview.Ends==preview.Created+PreviewSession.Lifetime&&preview.Digest.Length==64&&preview.Digest.All(char.IsAsciiHexDigitLower)
            &&preview.Digest!=other.Digest,"a preview session without a sign-in names itself by a random digest and ends with its lifetime");
        Console.WriteLine("PASS a hosted application session takes its sign-in session's digest and ends no later than it");

        var signInHtml=HostedAuthentication.Page("synthetic-token",15);
        Require(signInHtml.Contains("<meta name=\"robots\" content=\"noindex, nofollow\">",StringComparison.Ordinal),
            "the hosted sign-in page must declare noindex, nofollow");
        var webCheck=Directory.CreateTempSubdirectory("openetrm-hosted-web-paths-");
        try
        {
            File.WriteAllText(Path.Combine(webCheck.FullName,"app.js"),"// synthetic");
            Directory.CreateDirectory(Path.Combine(webCheck.FullName,"vendor"));
            File.WriteAllText(Path.Combine(webCheck.FullName,"vendor","tabulator.js"),"// synthetic");
            using var provider=new Microsoft.Extensions.FileProviders.PhysicalFileProvider(webCheck.FullName);
            Require(HostedAuthentication.IsWorkspacePath("/",provider),"workspace root redirects to sign-in");
            Require(HostedAuthentication.IsWorkspacePath("/app.js",provider),"existing workspace asset redirects to sign-in");
            Require(HostedAuthentication.IsWorkspacePath("/vendor/tabulator.js",provider),"existing vendor asset redirects to sign-in");
            Require(!HostedAuthentication.IsWorkspacePath("/pilot",provider),"unknown path returns 404 rather than redirecting to sign-in");
            Require(!HostedAuthentication.IsWorkspacePath("/robots.txt",provider),"missing robots.txt returns 404");
            Require(!HostedAuthentication.IsWorkspacePath("/vendor",provider),"asset directory returns 404");
            Require(!HostedAuthentication.IsWorkspacePath("/../app.js",provider),"path traversal returns 404");
        }
        finally{webCheck.Delete(true);}
        Console.WriteLine("PASS hosted sign-in page declares noindex and unknown unauthenticated paths do not redirect to sign-in");
    }

    static void Refused(Func<HostedConfiguration> read,string description,string? explanation=null)
    {
        try{read();}
        catch(InvalidOperationException e) when(explanation is null||e.Message.Contains(explanation,StringComparison.Ordinal)){return;}
        throw new Exception($"Accepted {description}, or refused it without saying so");
    }

    static void Require(bool condition,string message){if(!condition)throw new Exception(message);}
}
