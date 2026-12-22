using AcikArtirmaPazaryeri.Data;
using AcikArtirmaPazaryeri.Hubs;
using AcikArtirmaPazaryeri.Models;
using AcikArtirmaPazaryeri.Servisler;
using System.Reflection;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;


var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorPages();
// Web API (Api/MuzayedelerController). Enum'lar JSON'da sayı yerine adıyla yazılır/okunur ("Aktif", "IkinciEl").
builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
// Swagger: API'nin belgesi /swagger/v1/swagger.json, deneme arayüzü /swagger
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    o.SwaggerDoc("v1", new() { Title = "Açık Artırma Pazaryeri API", Version = "v1" });
    o.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, $"{Assembly.GetExecutingAssembly().GetName().Name}.xml"));
});
// Header'daki açık müzayede sayacı için (AcikMuzayedeSayaci)
builder.Services.AddMemoryCache();

builder.Services.AddDbContext<AcikArtirmaPazaryeriDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.")));

// Identity: kullanıcılar Kullanici sınıfıyla, roller IdentityRole ile tutulur; ikisi de bizim DbContext'imize kaydedilir.
builder.Services.AddIdentity<Kullanici, IdentityRole>(options =>
{
    options.Password.RequiredLength = 8;
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = false;
    options.Password.RequireNonAlphanumeric = false;
    options.User.RequireUniqueEmail = true;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    options.Lockout.MaxFailedAccessAttempts = 5;
})
    .AddEntityFrameworkStores<AcikArtirmaPazaryeriDbContext>()
    .AddDefaultTokenProviders();

// Giriş gerektiren bir sayfaya girişsiz gelen kullanıcı buraya yönlendirilir.
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Hesap/Giris";
    options.AccessDeniedPath = "/Hesap/ErisimEngellendi";
    // API isteklerinde giriş sayfasına yönlendirmek yerine 401 / 403 döndürülür.
    options.Events.OnRedirectToLogin = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }
        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }
        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
});

builder.Services.AddHttpClient<VinServisi>();
builder.Services.AddScoped<TeklifServisi>();
builder.Services.AddScoped<OnayServisi>();
// Süresi dolan müzayedeleri arka planda kapatır (Satildi / Satilmadi, kazanan).
builder.Services.AddHostedService<MuzayedeKapatmaServisi>();
// Örnek alıcıların canlı teklifleri: yalnızca Development'ta ve ayar açıksa.
var ornekHareket = builder.Configuration.GetSection("OrnekHareket").Get<OrnekHareketAyarlari>() ?? new OrnekHareketAyarlari();
ornekHareket.Acik = ornekHareket.Acik && builder.Environment.IsDevelopment();
builder.Services.AddSingleton(ornekHareket);
if (ornekHareket.Acik)
{
    builder.Services.AddHostedService<OrnekHareketServisi>();
}

// SignalR: teklifler sayfa yenilenmeden detay sayfasını izleyen herkese iletilir.
builder.Services.AddSignalR();

// Teklif uç noktası için rate limiting: aynı kullanıcı 10 saniyede en fazla 3 teklif gönderebilir.
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy("teklif", http => RateLimitPartition.GetFixedWindowLimiter(
        http.User.Identity?.Name ?? http.Connection.RemoteIpAddress?.ToString() ?? "anonim",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 3, Window = TimeSpan.FromSeconds(10), QueueLimit = 0 }));

    // Sınır aşılınca boş bir hata sayfası yerine detay sayfasına mesajla dönülür.
    options.OnRejected = (context, _) =>
    {
        var http = context.HttpContext;
        var tempData = http.RequestServices.GetRequiredService<ITempDataDictionaryFactory>().GetTempData(http);
        tempData["TeklifMesaj"] = "Çok sık teklif veriyorsunuz. Birkaç saniye bekleyip tekrar deneyin.";
        tempData["TeklifBasarili"] = false;
        tempData.Save();
        http.Response.Redirect(http.Request.Path.Value!.Replace("TeklifVer", "Detay"));
        return ValueTask.CompletedTask;
    };
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var context = services.GetRequiredService<AcikArtirmaPazaryeriDbContext>();
    var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
    var userManager = services.GetRequiredService<UserManager<Kullanici>>();
    var yoneticiEposta = app.Configuration["Yonetici:Eposta"]
        ?? throw new InvalidOperationException("Yönetici e-postası bulunamadı: User Secrets'a Yonetici:Eposta ekleyin.");
    var yoneticiSifre = app.Configuration["Yonetici:Sifre"]
        ?? throw new InvalidOperationException("Yönetici şifresi bulunamadı: User Secrets'a Yonetici:Sifre ekleyin.");
    context.Database.Migrate();

    var kategoriAgaci = new (string Ad, bool Arac, string[] Altlar)[]
    {
        ("Vasıta", true, new[] { "Otomobil", "Arazi, SUV & Pickup", "Elektrikli Araçlar", "Motosiklet",
            "Minivan & Panelvan", "Ticari Araçlar", "Deniz Araçları", "Hasarlı Araçlar", "Karavan",
            "Klasik Araçlar", "Hava Araçları", "ATV", "UTV", "Engelli Plakalı Araçlar" }),
        ("Elektronik", false, new[] { "Bilgisayar", "Cep Telefonu & Aksesuar", "Fotoğraf & Kamera",
            "Ev Elektroniği", "Elektrikli Ev Aletleri", "Oyunculara Özel", "Teknik Elektronik" }),
        ("Saat", false, Array.Empty<string>()),
        ("Koleksiyon", false, new[] { "Antika" }),
        ("Ev & Yaşam", false, new[] { "Ev Dekorasyon", "Bahçe & Yapı Market", "Ofis & Kırtasiye", "Anne & Bebek" }),
        ("Moda & Aksesuar", false, new[] { "Giyim & Aksesuar", "Takı & Mücevher" }),
        ("Hobi & Eğlence", false, new[] { "Hobi & Oyuncak", "Kitap, Dergi & Film", "Müzik", "Spor" }),
        ("Diğer Her Şey", false, Array.Empty<string>())
    };

// 1. haftanın seed'inden kalan adlar yeni adlara taşınır (eski dosya Windows-1254 kaydedildiği için
// "Vasıta" ve "Hasarlı" veritabanına bozuk karakterle yazılmış olabilir; baş harflerinden yakalıyoruz).
foreach (var k in context.Kategoriler.ToList())
    {
        if (k.UstKategoriId == null && k.KategoriAdi.StartsWith("Vas") && k.KategoriAdi != "Vasıta")
            k.KategoriAdi = "Vasıta";
        else if (k.KategoriAdi.StartsWith("Hasarl") && k.KategoriAdi != "Hasarlı Araçlar")
            k.KategoriAdi = "Hasarlı Araçlar";
        else if (k.KategoriAdi == "SUV/Arazi")
            k.KategoriAdi = "Arazi, SUV & Pickup";
        else if (k.KategoriAdi == "Telefon")
            k.KategoriAdi = "Cep Telefonu & Aksesuar";
    }
    context.SaveChanges();

    foreach (var (ad, arac, altlar) in kategoriAgaci)
    {
        var ust = context.Kategoriler.FirstOrDefault(k => k.KategoriAdi == ad && k.UstKategoriId == null);
        if (ust == null)
        {
            ust = new Kategori { KategoriAdi = ad, AracKategorisiMi = arac };
            context.Kategoriler.Add(ust);
            context.SaveChanges();
        }
        foreach (var altAd in altlar)
        {
            if (!context.Kategoriler.Any(k => k.KategoriAdi == altAd && k.UstKategoriId == ust.KategoriId))
            {
                context.Kategoriler.Add(new Kategori { KategoriAdi = altAd, AracKategorisiMi = arac, UstKategoriId = ust.KategoriId });
            }
        }
    }
    context.SaveChanges();

    // MarkaSeed'deki marka ve modellerden veritabanında olmayanlar eklenir.
    foreach (var marka in MarkaSeed.Getir())
    {
        var kayitliMarka = context.Markalar.Include(m => m.Modeller).FirstOrDefault(m => m.MarkaAdi == marka.MarkaAdi);
        if (kayitliMarka == null)
        {
            context.Markalar.Add(marka);
            continue;
        }
        foreach (var model in marka.Modeller.Where(m => !kayitliMarka.Modeller.Any(k => k.ModelAdi == m.ModelAdi)))
        {
            kayitliMarka.Modeller.Add(new AracModeli { ModelAdi = model.ModelAdi });
        }
    }
    context.SaveChanges();

    var roller = new List<string> { "Yonetici", "Satici", "Alici" };
    foreach (var rol in roller)
    {
        if (!await roleManager.RoleExistsAsync(rol))
        {
            var result = await roleManager.CreateAsync(new IdentityRole(rol));
            if (!result.Succeeded)
            {
                throw new Exception($"Rol oluşturulamadı: {rol}");
            }
        }
    }
    var yonetici = await userManager.FindByEmailAsync(yoneticiEposta);
    if (yonetici == null)
    {
        yonetici = new Kullanici
        {
            UserName = yoneticiEposta,
            Email = yoneticiEposta,
            Ad = "Kaan",
            Soyad = "Yorgun",
            EmailConfirmed = true
        };
        var sonuc = await userManager.CreateAsync(yonetici, yoneticiSifre);
        if (sonuc.Succeeded)
        {
            await userManager.AddToRoleAsync(yonetici, "Yonetici");
        }
        else
        {
            throw new Exception($"Yönetici oluşturulamadı: {string.Join(", ", sonuc.Errors.Select(e => e.Description))}");
        }
    }

    // Sunum için örnek satıcılar, alıcılar, ilanlar ve teklifler (Data/OrnekIlanlar.json)
    await OrnekIlanSeed.HazirlaAsync(context, userManager, app.Environment.ContentRootPath, app.Environment.WebRootPath,
        otomatikTeklifKoy: ornekHareket.Acik);
}


// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

// Olmayan bir adrese gidilince tasarımdaki 404 sayfası gösterilir.
// API istekleri hariç: onlar HTML sayfa değil, JSON hata (ProblemDetails) ya da boş 401/403 alır.
app.UseWhen(context => !context.Request.Path.StartsWithSegments("/api"),
    sayfalar => sayfalar.UseStatusCodePagesWithReExecute("/Bulunamadi"));

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();
app.MapHub<MuzayedeHub>("/hubs/muzayede");
app.MapControllers();

app.Run();
