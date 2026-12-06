using AcikArtirmaPazaryeri.Data;
using AcikArtirmaPazaryeri.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace AcikArtirmaPazaryeri.ViewComponents
{
    // Header'daki "● 106 açık müzayede" sayacı. Her sayfada veritabanına gitmesin diye 30 sn önbellekte tutulur.
    public class AcikMuzayedeSayaci : ViewComponent
    {
        private readonly AcikArtirmaPazaryeriDbContext _context;
        private readonly IMemoryCache _onbellek;

        public AcikMuzayedeSayaci(AcikArtirmaPazaryeriDbContext context, IMemoryCache onbellek)
        {
            _context = context;
            _onbellek = onbellek;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            var sayi = await _onbellek.GetOrCreateAsync("acik-muzayede-sayisi", giris =>
            {
                giris.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30);
                var simdi = DateTime.UtcNow;
                return _context.Muzayedeler.CountAsync(m =>
                    m.Durum == MuzayedeDurumu.Aktif && m.BaslangicZamani <= simdi && m.BitisZamani > simdi);
            });
            return View(sayi);
        }
    }
}
