using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SkiaSharp;
using TT_Website.Data;
using TT_Website.Models;
using TT_Website.Services;

namespace TT_Website.Tests;

public sealed class PortalWorkflowTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("tt-portal-").FullName;
    private readonly DbContextOptions<AppDbContext> options;
    private readonly Clock clock = new();
    private readonly EphemeralDataProtectionProvider keys = new();
    private readonly NoticeEvents events = new();
    private readonly InstagramGate gate = new();
    private readonly FakeMeta meta = new();
    private readonly NewsMedia media;
    private readonly InstagramApi api;
    private readonly InstagramSync sync;
    private static PortalAdmin Admin(string id="a") => new(new Viewer(id));
    private DraftService Reviews(string id="a") => new(options,Admin(id),events);
    private Notifications Inbox(string id="a") => new(options,Admin(id),events);

    public PortalWorkflowTests()
    {
        options=new DbContextOptionsBuilder<AppDbContext>().UseSqlite(new SqliteConnectionStringBuilder
        {
            DataSource=Path.Combine(folder,"test.db"),Pooling=false
        }.ToString()).Options;
        using var db=new AppDbContext(options);
        db.Database.Migrate();
        media=new(options);
        api=new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
            {["Instagram:AppId"]="123",["Instagram:ConfigId"]="456",["Instagram:AppSecret"]="mock-secret"}).Build(),meta,media);
        sync=new(options,api,keys,gate,events,clock);
    }

    [Fact]
    public async Task ThrottlingStopsTheBatchWithoutAdvancingTheCheckpoint()
    {
        await Connect();
        clock.Advance(120);
        meta.Fault="limit";
        Assert.Equal(InstagramApi.Limited,await sync.Run(true));
        Assert.Null((await sync.Read()).LastSuccess);
        Assert.Empty(await Reviews().List());
        Assert.Empty(await sync.Run(true));
        clock.Advance(5);
        meta.Fault="";
        Assert.Contains("2 neue",await sync.Run(true));
    }

    [Fact]
    public async Task ReelsNeverRequestVideoOrExposeAnUnwantedSource()
    {
        var post=new IgPost("999","VIDEO","🏓\n#Verein\nhttps://example.org",new DateTime(2026,1,1),
            "https://www.instagram.com/reel/demo/",null,"REELS");
        var news=await api.CreateDraft(post,new() { Link=false, Hashtags=false },"mock",default);
        Assert.Equal("Neues vom TSV Bogen – 01.01.2026",news.Title);
        Assert.DoesNotContain("#",news.Content);
        Assert.Equal(post.Permalink,news.VideoSource);
        Assert.Null(news.Source);
        Assert.Empty(meta.Urls);
        Assert.Empty(news.Photos);
        Assert.False(DraftService.ValidSource("https://www.instagram.com.evil.invalid/reel/demo/"));
    }

    [Fact]
    public async Task RejectedMediaExpireWithoutRemovingTheImportOrSharedImages()
    {
        await Connect();
        await sync.Run();
        var rows=await Reviews().List();
        var first=rows.First();
        await Reviews().Change(first.Id,first.Revision,ReviewState.Rejected);
        using var db=new AppDbContext(options);
        await db.InstagramImports.Where(i=>i.Id==first.Id)
            .ExecuteUpdateAsync(s=>s.SetProperty(i=>i.Decided,DateTime.UtcNow.AddDays(-91)));
        await db.NewsAssets.ExecuteUpdateAsync(s=>s.SetProperty(a=>a.Added,DateTime.UtcNow.AddDays(-95)));
        await media.Clean(default);
        var rejected=await Reviews().Get(first.Id);
        Assert.Empty(rejected!.Draft.Photos);
        Assert.NotEmpty((await Reviews().Get(rows.Last().Id))!.Draft.Photos);
        Assert.NotEmpty(db.NewsAssets);
        await sync.Run();
        Assert.Equal(2,db.InstagramImports.Count());
        Assert.Equal(ReviewState.Rejected,(await Reviews().Get(first.Id))!.Status);
    }

    private async Task Connect(InstagramSync? connection=null)
    {
        connection ??= sync;
        var invite=await connection.Invite();
        Assert.StartsWith("https://tischtennis-bogen.de/instagram/connect#",invite);
        var key=invite.Split('#')[1];
        var cookie=new string('a',64);
        var link=await connection.Begin(key,cookie);
        Assert.StartsWith("https://www.facebook.com/dialog/oauth?",link);
        var query=QueryHelpers.ParseQuery(new Uri(link).Query);
        Assert.Equal("456",query["config_id"].ToString());
        Assert.Equal("123",query["client_id"].ToString());
        Assert.Equal("code",query["response_type"].ToString());
        Assert.Equal(api.Redirect,query["redirect_uri"].ToString());
        Assert.False(query.ContainsKey("scope"));
        Assert.DoesNotContain("secret",link);
        var state=query["state"].ToString();
        Assert.Contains("ungültig",await connection.Begin(key,cookie));
        Assert.Contains("ungültig",await connection.Callback(state,new string('x',64),"code",default));
        Assert.Contains("verbunden",await connection.Callback(state,cookie,"code",default));
        Assert.Contains("ungültig",await connection.Callback(state,cookie,"code",default));
    }

    [Fact]
    public async Task AdminSetupStoresOnlyProtectedSecretAndInvalidatesPendingInvites()
    {
        var local = new InstagramApi(new ConfigurationBuilder().Build(),meta,media);
        var service = new InstagramSync(options,local,keys,gate,events,clock);
        Assert.False(service.Setup(await service.Read()).Ready);
        Assert.DoesNotContain("https://",await service.Invite());
        var input=new InstagramSetup { AppId="123", ConfigId="456", Username="@Tischtennis1883Bogen" };
        Assert.Contains("Secret",await service.SaveSetup(input,""));
        Assert.Equal(InstagramSync.Saved,await service.SaveSetup(input,"new-secret"));
        var row=await service.Read();
        Assert.DoesNotContain("new-secret",row.ProtectedAppSecret!);
        Assert.True(service.Setup(row).Ready);
        Assert.Equal("tischtennis1883bogen",row.ExpectedUsername);
        var key=(await service.Invite()).Split('#')[1];
        Assert.Equal(InstagramSync.Saved,await service.SaveSetup(input,""));
        Assert.Equal(row.ProtectedAppSecret,(await service.Read()).ProtectedAppSecret);
        Assert.Contains("ungültig",await service.Begin(key,"abc"));
        input.AppId="123&bad";
        Assert.Contains("prüfen",await service.SaveSetup(input,"secret"));
        input.AppId="987";
        Assert.Contains("Secret",await service.SaveSetup(input,""));
        await Connect(service);
        Assert.Contains("client_secret=new-secret",meta.Urls.Single(u=>u.Contains("oauth/access_token")));
        Assert.Contains("trennen",await service.SaveSetup(input,"another-secret"));
        Assert.Equal("Verbindung bestätigt.",await service.Check(default));
    }

    [Fact]
    public async Task ChangedPortfolioStopsImportsWithoutReplacingCredentials()
    {
        await Connect();
        var before=await sync.Read();
        meta.Business="777";
        var key=(await sync.Invite()).Split('#')[1];
        var cookie=new string('b',64);
        var state=QueryHelpers.ParseQuery(new Uri(await sync.Begin(key,cookie)).Query)["state"].ToString();
        Assert.Contains("Abweichendes Business-Portfolio",await sync.Callback(state,cookie,"code",default));
        Assert.Equal(before.Token,(await sync.Read()).Token);
        Assert.Equal(InstagramApi.Renew,await sync.Check(default));
        Assert.Equal(InstagramApi.Renew,await sync.Run());
        Assert.DoesNotContain(meta.Urls,url=>url.Contains("/media?"));
    }

    [Fact]
    public async Task CancellationConsumesStateAndLeavesConnectionUntouched()
    {
        await Connect();
        var before=await sync.Read();
        var key=(await sync.Invite()).Split('#')[1];
        var cookie=new string('b',64);
        var state=QueryHelpers.ParseQuery(new Uri(await sync.Begin(key,cookie)).Query)["state"].ToString();
        Assert.Contains("abgebrochen",await sync.Callback(state,cookie,"",default,true));
        Assert.Contains("ungültig",await sync.Callback(state,cookie,"code",default));
        Assert.Equal(before.Token,(await sync.Read()).Token);
    }

    [Fact]
    public async Task UnifiedLoginAcceptsNoExpiryAndSelectsAssignedAccountAcrossPages()
    {
        meta.NoExpiry=true;
        await Connect();
        var row=await sync.Read();
        Assert.Equal("77",row.BusinessId);
        Assert.Equal("88",row.SystemUserId);
        Assert.Equal("99",row.Account);
        Assert.Equal("456",row.ConfigId);
        Assert.Null(row.Expires);
        Assert.Null(row.Refresh);
        clock.Advance(90*1440);
        Assert.Equal("Verbindung bestätigt.",await sync.Check(default));
        Assert.Contains("2 neue",await sync.Run(true));
        Assert.Contains(meta.Urls,u=>u.Contains("/99/media?"));
        Assert.DoesNotContain(meta.Urls,u=>u.Contains("fake-access") || u.Contains("system_user_access_tokens"));
        meta.Fault="revoked";
        Assert.Equal(InstagramApi.Renew,await sync.Run());
        var calls=meta.Urls.Count;
        clock.Advance(1440);
        await sync.Run(true);
        Assert.Equal(calls,meta.Urls.Count);
    }

    [Fact]
    public async Task DeniedRefreshPreservesValidAccessUntilExpiration()
    {
        await Connect();
        var original=await sync.Read();
        clock.Advance(51*1440);
        meta.Fault="refresh";
        Assert.Contains("2 neue",await sync.Run(true));
        var current=await sync.Read();
        Assert.Equal(original.Token,current.Token);
        Assert.Null(current.Refresh);
        clock.Advance(10*1440);
        Assert.Equal(InstagramApi.Renew,await sync.Run());
    }

    [Fact]
    public async Task LegacyConnectionIsPreservedButNeverUsedWithMetaGraph()
    {
        await Connect();
        using var db=new AppDbContext(options);
        await db.InstagramConnections.ExecuteUpdateAsync(s=>s.SetProperty(c=>c.BusinessId,(string?)null));
        var before=await sync.Read();
        meta.Urls.Clear();
        Assert.Equal(InstagramApi.Renew,await sync.Run());
        Assert.Empty(meta.Urls);
        Assert.Equal(before.Token,(await sync.Read()).Token);
        await Connect();
        Assert.Equal(before.Activated,(await sync.Read()).Activated);
    }

    [Fact]
    public async Task OAuthHasOneTimeStateExpiryAndAccountBinding()
    {
        var key=(await sync.Invite()).Split('#')[1];
        clock.Advance(16);
        Assert.Contains("abgelaufen",await sync.Begin(key,"abc"));
        var next=(await sync.Invite()).Split('#')[1];
        var cookie=new string('b',64);
        var state=QueryHelpers.ParseQuery(new Uri(await sync.Begin(next,cookie)).Query)["state"].ToString();
        meta.Name="other_account";
        Assert.Contains("Vereinsaccount",await sync.Callback(state,cookie,"code",default));
        Assert.Empty((await sync.Read()).Token);
        Assert.Contains("abgelaufen",await sync.Callback(state,cookie,"code",default));
    }

    [Fact]
    public async Task FirstConnectionManualAndAutomaticRunsRespectActivationAndRefresh()
    {
        await Connect();
        var before=await sync.Read();
        Assert.Equal(before.Activated!.Value.AddHours(2),before.Next);
        Assert.DoesNotContain("fake-access",before.Token);
        clock.Advance(40);
        Assert.Empty(await sync.Run(true));
        Assert.Empty(await Reviews().List());
        Assert.Contains("2 neue",await sync.Run());
        Assert.Equal(before.Next,(await sync.Read()).Next);
        var rows=await Reviews().List();
        Assert.Equal(2,rows.Count);
        Assert.DoesNotContain(rows,d=>d.MediaId=="100");
        Assert.All(rows,d=>Assert.False(d.Draft.IsPublished));
        var album=rows.Single(x=>x.MediaId=="200");
        Assert.Equal(12,album.Draft.Photos.Count);
        Assert.True(album.Draft.Photos[1].Video);
        Assert.Equal(album.Draft.Photos.First().Path,album.Draft.ImagePath);
        Assert.Contains("\n\n",album.Draft.Content);
        Assert.Equal("Finale in Bogen!",album.Draft.Title);
        Assert.Contains("#Verein",album.Draft.Content);
        Assert.Equal(13,meta.Pictures);
        Assert.DoesNotContain(meta.Urls,url=>url.Contains("evil") || url.Contains(".mp4"));
        clock.Advance(80);
        Assert.Contains("Keine neuen",await sync.Run(true));
        Assert.Equal(13,meta.Pictures);
        var config=await sync.Read();
        config.Automatic=false;
        await sync.Settings(config);
        clock.Advance(51*1440);
        await sync.Run(true);
        Assert.Contains(meta.Urls,u=>u.Contains("/77/system_user_access_tokens"));
        Assert.True(meta.RefreshProofValid);
        Assert.NotEqual(before.Token,(await sync.Read()).Token);
        Assert.Equal(before.Activated,(await sync.Read()).Activated);
        await sync.Disconnect();
        await Connect();
        Assert.Equal(before.Activated,(await sync.Read()).Activated);
        clock.Advance(61*1440);
        Assert.Equal(InstagramApi.Renew,await sync.Run());
    }

    [Fact]
    public async Task FailureIsRecordedAndRecoveryCreatesOnlyOneDraft()
    {
        await Connect();
        meta.Fault="offline";
        Assert.Equal(InstagramApi.Failed,await sync.Run());
        Assert.Null((await sync.Read()).LastSuccess);
        meta.Fault="invalid";
        Assert.Equal(InstagramApi.Failed,await sync.Run());
        meta.Fault="image";
        Assert.Contains("fehlgeschlagen",await sync.Run());
        using var db=new AppDbContext(options);
        Assert.Equal(2,db.InstagramImports.Count(x=>x.Status==ReviewState.ImportFailed));
        Assert.Empty(await Inbox().List());
        meta.Fault="";
        Assert.Contains("2 neue",await sync.Run(retry:true));
        Assert.Equal(2,db.InstagramImports.Count());
        Assert.Equal(2,(await Inbox().List()).Count);
    }

    [Fact]
    public async Task ParallelManualCheckIsExcludedAndFilteredPostsStayOut()
    {
        await Connect();
        var edit=await sync.Read();
        edit.Albums=false;edit.Hashtags=false;edit.Link=false;
        await sync.Settings(edit);
        meta.Block=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first=sync.Run();
        await meta.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Contains("bereits",await sync.Run());
        meta.Block.SetResult();
        await first;
        var draft=Assert.Single(await Reviews().List()).Draft;
        Assert.Null(draft.Source);
        Assert.DoesNotContain("#",draft.Content);
    }

    [Fact]
    public async Task PendingImagesSearchRolesReviewAndDeletionAreIsolated()
    {
        await Connect();
        int calls=0;
        events.Changed+=()=>calls++;
        await sync.Run();
        var d=(await Reviews().List()).First();
        using var db=new AppDbContext(options);
        var news=new NewsService(db,new TestWebHostEnvironment());
        Assert.Empty(await news.GetLatestAsync(10));
        Assert.Empty(await new NewsArchiveService(options,new TestWebHostEnvironment()).SearchAsync("Finale"));
        var id=d.Draft.ImagePath!.Split('/').Last();
        Assert.IsType<Microsoft.AspNetCore.Http.HttpResults.NotFound>(await NewsMedia.Serve(new DefaultHttpContext(),db,id,null));
        var adminHttp=new DefaultHttpContext {User=Viewer.Principal("a")};
        Assert.IsType<Microsoft.AspNetCore.Http.HttpResults.FileContentHttpResult>(await NewsMedia.Serve(adminHttp,db,id,"small"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(()=>Reviews("").List());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(()=>Reviews("").Change(d.Id,d.Revision,ReviewState.Accepted));
        var a=Inbox();var b=Inbox("b");
        var notice=(await a.List()).Single(n=>n.Url=="/admin/drafts/"+d.Id);
        await a.Read(notice.Key);
        Assert.Equal(1,(await a.List()).Count(n=>n.Unread));
        Assert.Equal(2,(await b.List()).Count(n=>n.Unread));
        var post=d.Draft; post.Title="Manuell";
        await Reviews().Change(d.Id,d.Revision,ReviewState.Pending,post);
        await sync.Run();
        var saved=await Reviews().Get(d.Id);
        Assert.Equal("Manuell",saved!.Draft.Title);
        await Assert.ThrowsAsync<InvalidOperationException>(()=>Reviews("b").Change(d.Id,d.Revision,ReviewState.Rejected));
        async Task<bool> Decide(string user)
        {
            try { await Reviews(user).Change(d.Id,saved.Revision,ReviewState.Accepted); return true; }
            catch (InvalidOperationException) { return false; }
        }
        var results=await Task.WhenAll(Task.Run(()=>Decide("a")),Task.Run(()=>Decide("b")));
        Assert.Single(results,x=>x);
        var published=Assert.Single(await news.GetPublishedAsync());
        Assert.Equal("Manuell",published.Title);
        Assert.Equal(1,(await b.List()).Count(n=>n.Unread));
        Assert.IsType<Microsoft.AspNetCore.Http.HttpResults.FileContentHttpResult>(await NewsMedia.Serve(new DefaultHttpContext(),db,id,null));
        await news.DeleteAsync(published.Id);
        await sync.Run();
        Assert.Empty(await news.GetPublishedAsync());
        Assert.Equal(ReviewState.Accepted,(await Reviews().Get(d.Id))!.Status);
        Assert.True(calls>=5);
    }

    [Fact]
    public async Task RejectRestoreAndMemberDecisionsAreSharedButReadingIsPersonal()
    {
        await Connect();await sync.Run();
        var d=(await Reviews().List()).First();
        await Reviews().Change(d.Id,d.Revision,ReviewState.Rejected,reason:"intern");
        await sync.Run();
        Assert.Equal(1,(await Inbox().List()).Count(n=>n.Unread));
        var rejected=(await Reviews().Get(d.Id))!;
        Assert.Equal("intern",rejected.Reason);
        await Reviews().Change(d.Id,rejected.Revision,ReviewState.Pending);
        Assert.Equal(2,(await Inbox().List()).Count(n=>n.Unread));
        using var db=new AppDbContext(options);
        Assert.Empty(db.NewsPosts);
        var application=new MembershipApplication { FirstName="Privat" };
        await new MemberApplicationService(db,events).AddAsync(application);
        var member=Assert.Single(await Inbox().List(),n=>n.Member);
        Assert.DoesNotContain("Privat",member.Text);
        Assert.Equal("/admin/member-applications/"+application.Id,member.Url);
        await Inbox().Read();
        Assert.DoesNotContain(await Inbox().List(),n=>n.Unread);
        Assert.True((await Inbox("b").List()).Single(n=>n.Member).Unread);
        Assert.True(await Inbox().Complete(application.Id));
        Assert.False(await Inbox("b").Complete(application.Id));
        Assert.True((await Inbox("b").List()).Single(n=>n.Member).Done);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(()=>Inbox("").List());
    }

    [Fact]
    public async Task ImagesAreValidatedDeduplicatedAndOrphansExpired()
    {
        var path=await media.Store(new MemoryStream(FakeMeta.Picture),default);
        Assert.Equal(path,await media.Store(new MemoryStream(FakeMeta.Picture),default));
        await Assert.ThrowsAsync<InvalidDataException>(()=>media.Store(new MemoryStream("not image"u8.ToArray()),default));
        Assert.False(InstagramApi.AllowedCdn(new("https://cdninstagram.com.invalid/a")));
        Assert.False(InstagramApi.AllowedCdn(new("https://127.0.0.1/x")));
        Assert.False(InstagramApi.AllowedCdn(new("http://a.fbcdn.net/x")));
        using var db=new AppDbContext(options);
        Assert.Single(db.NewsAssets);
        await db.NewsAssets.ExecuteUpdateAsync(s=>s.SetProperty(a=>a.Added,DateTime.UtcNow.AddDays(-4)));
        await media.Clean(default);
        Assert.Empty(db.NewsAssets);
    }

    [Fact]
    public async Task ProtectedReceiptDeduplicatesAndRetriesOnlyUndeliveredMail()
    {
        var requests=new MemberRequests(options,keys,new(),clock);
        var form=ValidForm();
        var ticket=requests.Review(form);
        var first=await requests.Receive(ticket,default);
        Assert.DoesNotContain("Muster",first.Payload);
        Assert.Equal(first.Id,(await requests.Receive(ticket,default)).Id);
        form.Id=Guid.NewGuid();
        Assert.Equal(first.Id,(await requests.Receive(requests.Review(form),default)).Id);
        await Assert.ThrowsAnyAsync<Exception>(()=>requests.Receive("bad"+ticket,default));
        using var db=new AppDbContext(options);
        var delivery=new Delivery();
        var outbox=new MemberOutbox(db,requests,delivery,clock);
        await outbox.Drain(default);
        var row=Assert.Single(db.MemberMessages);
        Assert.True(row.ToMember);
        Assert.False(row.ToClub);
        Assert.NotEmpty(row.Payload);
        Assert.Contains("Vorgangsnummer",delivery.Body);
        Assert.Contains("noch nicht bestätigt",delivery.Body);
        Assert.Contains("Kündigung",delivery.Body);
        Assert.Contains("Absatz\nzwei",delivery.Body);
        clock.Advance(3);
        await outbox.Drain(default);
        Assert.Equal(1,delivery.Receipts);
        Assert.Equal(2,delivery.Club);
        Assert.Empty(row.Payload);
        Assert.Empty(db.MemberApplications);
    }

    private static MemberRequest ValidForm() => new()
    {
        Current=new(){First="Max",Last="Muster",Street="Weg",Number="1",City="Bogen",Zip="94327",Email="test@example.org"},
        Cancel=true, Notes="Absatz\nzwei"
    };

    [Fact]
    public void MemberRulesDatesCombinationsAndHeaderSafety()
    {
        var form=ValidForm();
        Assert.Null(form.Validate());
        form.Specific=true;Assert.NotNull(form.Validate());
        form.CancelOn=new DateOnly(2028,6,30);
        Assert.Contains("30.06.2028",form.Compose(new()).Text);
        form.Support=true;Assert.NotNull(form.Validate());
        form.Cancel=false;Assert.Null(form.Validate());
        form.Change=true;Assert.NotNull(form.Validate());
        form.Updated.City="Beispielstadt";Assert.Null(form.Validate());
        Assert.Contains("Beispielstadt",form.Compose(new()).Text);
        form.Support=false;
        Assert.Contains("Stammdatenänderung",form.Compose(new()).Subject);
        form.Change=false;Assert.NotNull(form.Validate());
        form.Cancel=true;form.Current.First="x\r\nBcc: other@example.org";Assert.NotNull(form.Validate());
        form.Current.First="";Assert.NotNull(form.Validate());
        form.Current.First="Max";form.Notes=new string('x',2001);Assert.NotNull(form.Validate());
    }

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset now=new(2026,1,1,0,0,0,TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow()=>now;
        public void Advance(int minutes) => now=now.AddMinutes(minutes);
    }
    private sealed class Viewer(string id) : AuthenticationStateProvider
    {
        public static ClaimsPrincipal Principal(string id)=>new(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier,id),new Claim(ClaimTypes.Role,id==""?"Member":"Admin")],"test"));
        public override Task<AuthenticationState> GetAuthenticationStateAsync()=>Task.FromResult(new AuthenticationState(Principal(id)));
    }
    private sealed class Delivery : IRequestDelivery
    {
        public string Body="";
        public int Club,Receipts;
        public Task SendRequestAsync(RequestLetter letter,DateTime received,bool confirmation,CancellationToken ct)
        {
            if (confirmation) { Body=letter.Body(received,true); Receipts++; }
            else if (++Club==1) throw new IOException("SMTP unavailable");
            return Task.CompletedTask;
        }
    }

    private sealed class FakeMeta : HttpMessageHandler,IHttpClientFactory
    {
        public List<string> Urls=[];
        public string Name="tischtennis1883bogen",Fault="",Business="77";
        public bool NoExpiry, RefreshProofValid;
        public int Pictures;
        public TaskCompletionSource? Block;
        public TaskCompletionSource Started=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public HttpClient CreateClient(string name)=>new(this,false);
        public static byte[] Picture
        {
            get
            {
                using var bmp=new SKBitmap(8,8);
                bmp.Erase(SKColors.Red);
                using var result=bmp.Encode(SKEncodedImageFormat.Png,90);
                return result.ToArray();
            }
        }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
        {
            var uri=req.RequestUri!;
            Urls.Add(uri.AbsoluteUri);
            if (uri.Host=="a.cdninstagram.com")
            {
                Pictures++;
                var content=new ByteArrayContent(Fault=="image" ? [0,1] : Picture);
                content.Headers.ContentType=new("image/jpeg");
                return new(HttpStatusCode.OK){Content=content};
            }
            if (Fault=="offline") throw new HttpRequestException();
            if (Fault=="invalid") return new(HttpStatusCode.OK){ Content=new StringContent("no json",Encoding.UTF8,"application/json") };
            static HttpResponseMessage Result(object obj)=>new(HttpStatusCode.OK){Content=JsonContent.Create(obj)};
            var path=uri.AbsolutePath;
            Assert.Equal("graph.facebook.com",uri.Host);
            if (path=="/v27.0/oauth/access_token") return NoExpiry
                ? Result(new {access_token="fake-access"}) : Result(new {access_token="fake-access",expires_in=5184000});
            Assert.Equal("Bearer",req.Headers.Authorization?.Scheme);
            Assert.DoesNotContain("access_token=",uri.Query);
            if (Fault=="revoked") return Result(new { error=new { code=190 } });
            if (path.EndsWith("/system_user_access_tokens"))
            {
                var args=QueryHelpers.ParseQuery(await req.Content!.ReadAsStringAsync(ct));
                var proof=System.Security.Cryptography.HMACSHA256.HashData("mock-secret"u8, "fake-access"u8);
                RefreshProofValid=req.Method==HttpMethod.Post && args["system_user_id"]=="88" &&
                    args["appsecret_proof"]==Convert.ToHexStringLower(proof) && args["set_token_expires_in_60_days"]=="true";
                if (Fault=="refresh") return Result(new { error=new { code=200 } });
                return Result(new {access_token="refreshed"});
            }
            if (path.EndsWith("/me")) return Result(new{id="88",client_business_id=Business});
            var more=uri.Query.Contains("after=");
            var paging=new{ next="https://evil.invalid",cursors=new{after="next"} };
            if (path.EndsWith("/assigned_instagram_accounts")) return more
                ? Result(new {data=new[]{new {id="99",username=Name}}})
                : Result(new {data=new[]{new {id="101",username="unrelated"}},paging});
            if (path.EndsWith("/99")) return Result(new {id="99"});
            if (Fault=="limit" && path.EndsWith("/children")) return new(HttpStatusCode.TooManyRequests);
            if (path.EndsWith("/children"))
            {
                var photos=Enumerable.Range(more ? 6 : 0,6).Select(i=>new {id=i.ToString(),media_type=i==1?"VIDEO":"IMAGE",
                    media_url=i==1?"https://a.cdninstagram.com/file.mp4":"https://a.cdninstagram.com/"+i,thumbnail_url="https://a.cdninstagram.com/thumb"}).ToArray();
                return Result(new {data=photos,paging=more?null:paging});
            }
            object Post(string id)=>new {id,media_type=id=="200"?"CAROUSEL_ALBUM":"IMAGE",
                timestamp=id=="100"?"2025-01-01T10:00:00+0000":"2026-01-01T00:01:00+0000",
                caption="🏓\n#Verein\n\nFinale in Bogen! Weitere Infos",permalink="https://www.instagram.com/p/ok/",
                media_url="https://a.cdninstagram.com/photo"};
            if (!path.EndsWith("/media")) return Result(Post(path.Split('/').Last()));
            Started.TrySetResult();
            if (Block!=null) await Block.Task.WaitAsync(ct);
            return more ? Result(new{data=new[]{Post("300"),Post("200")}}) : Result(new{data=new[]{Post("100"),Post("200")},paging});
        }
    }

    public void Dispose() { meta.Dispose(); Directory.Delete(folder,true); }
}
