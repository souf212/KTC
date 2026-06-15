using Microsoft.AspNetCore.Mvc;
using Microsoft.Playwright;

namespace KtcWeb.API.Controllers
{
    [ApiController]
    [Route("api/dashboard")]
    public class DashboardExportController(IConfiguration configuration) : ControllerBase
    {
        [HttpGet("export-pdf")]
        public async Task<IActionResult> ExportPdf(
            [FromQuery] string dashboardUid,
            [FromQuery] string slug,
            [FromQuery] string from,
            [FromQuery] string to,
            [FromQuery] string title = "KTC Monitoring — Tableau de bord ATM",
            [FromQuery] string subtitle = "Rapport de supervision")
        {
            var grafanaBaseUrl = configuration["Grafana:BaseUrl"] ?? "http://localhost:3000/grafana";
            var generatedAt    = DateTime.Now.ToString("dd/MM/yyyy à HH:mm");
            var periodLabel    = FormatPeriod(from, to);
            var url = $"{grafanaBaseUrl}/d/{dashboardUid}/{slug}?orgId=1&from={Uri.EscapeDataString(from)}&to={Uri.EscapeDataString(to)}&timezone=browser&theme=light&kiosk";

            try
            {
                using var playwright = await Playwright.CreateAsync();
                await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
                {
                    Headless = true
                });

                var page = await browser.NewPageAsync(new BrowserNewPageOptions
                {
                    // Tall initial viewport so Grafana renders all panels into the DOM
                    ViewportSize = new ViewportSize { Width = 1920, Height = 4000 }
                });

                await page.EmulateMediaAsync(new PageEmulateMediaOptions { ColorScheme = ColorScheme.Light });

                await page.GotoAsync(url, new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle, Timeout = 20000 });

                // Scroll slowly through the page to force lazy-rendered panels into the DOM
                await page.EvaluateAsync(@"
                    (async () => {
                        const delay = ms => new Promise(r => setTimeout(r, ms));
                        const step  = 400;
                        let   pos   = 0;
                        while (pos < document.body.scrollHeight) {
                            window.scrollTo(0, pos);
                            pos += step;
                            await delay(80);
                        }
                        window.scrollTo(0, 0);
                    })()
                ");

                // Wait for network requests triggered by newly visible panels
                try { await page.WaitForLoadStateAsync(LoadState.NetworkIdle, new PageWaitForLoadStateOptions { Timeout = 10000 }); }
                catch { /* ignore timeout */ }

                // Wait for loading spinners to disappear
                try
                {
                    await page.WaitForFunctionAsync(
                        "() => document.querySelectorAll('[class*=\"panel-loading\"]').length === 0",
                        new PageWaitForFunctionOptions { Timeout = 10000 });
                }
                catch { /* proceed even if some panels are still loading */ }

                await page.WaitForTimeoutAsync(1500);

                // Resize viewport to actual full document height so nothing is clipped
                var fullHeight = await page.EvaluateAsync<int>("document.documentElement.scrollHeight");
                await page.SetViewportSizeAsync(1920, Math.Max(fullHeight, 1080));

                var bannerHtml =
                    $"<div style=\"background:linear-gradient(135deg,#14532D 0%,#166534 50%,#16a34a 100%);padding:18px 28px;display:flex;align-items:center;justify-content:space-between;margin-bottom:12px;border-radius:0 0 8px 8px;\">" +
                    $"<div style=\"display:flex;align-items:center;gap:16px;\">" +
                    $"<div style=\"background:rgba(255,255,255,0.15);border-radius:10px;width:48px;height:48px;display:flex;align-items:center;justify-content:center;font-size:24px;color:white;\">&#128202;</div>" +
                    $"<div>" +
                    $"<div style=\"color:white;font-size:20px;font-weight:700;letter-spacing:0.4px;font-family:Arial,sans-serif;\">KTC MONITORING</div>" +
                    $"<div style=\"color:rgba(255,255,255,0.8);font-size:12px;margin-top:3px;font-family:Arial,sans-serif;\">{HtmlEncode(subtitle)}</div>" +
                    $"</div></div>" +
                    $"<div style=\"text-align:right;font-family:Arial,sans-serif;\">" +
                    $"<div style=\"color:rgba(255,255,255,0.65);font-size:10px;text-transform:uppercase;letter-spacing:0.8px;\">P&#233;riode d&#39;analyse</div>" +
                    $"<div style=\"color:white;font-size:14px;font-weight:600;margin-top:2px;\">{HtmlEncode(periodLabel)}</div>" +
                    $"<div style=\"color:rgba(255,255,255,0.6);font-size:10px;margin-top:6px;\">G&#233;n&#233;r&#233; le {HtmlEncode(generatedAt)}</div>" +
                    $"</div></div>";

                await page.EvaluateAsync($@"
                    const banner = document.createElement('div');
                    banner.id = 'ktc-pdf-banner';
                    banner.innerHTML = {JsStringLiteral(bannerHtml)};
                    document.body.insertBefore(banner, document.body.firstChild);
                ");

                await page.AddStyleTagAsync(new PageAddStyleTagOptions
                {
                    Content = @"
                        html, body { background: #F8FAFC !important; }

                        nav, header,
                        [class*='sidemenu'], [class*='SideMenu'],
                        [class*='navbar'], [class*='NavBar'],
                        [class*='toolbar'], [class*='Toolbar'],
                        [class*='page-header'], [class*='PageHeader'],
                        [class*='top-bar'], [class*='TopBar'],
                        [class*='breadcrumb'], [class*='Breadcrumb'],
                        [class*='react-resizable-handle'],
                        [class*='panel-menu-trigger'],
                        [class*='panel-title-container'] button,
                        [class*='dashboard-controls'] {
                            display: none !important;
                        }

                        [class*='dashboard-grid'],
                        [class*='react-grid-layout'],
                        [class*='canvas-content'] {
                            background: #F8FAFC !important;
                            padding: 8px !important;
                        }

                        [class*='react-grid-item'],
                        [class*='panel-container'] {
                            background: #ffffff !important;
                            border: 1px solid #E2E8F0 !important;
                            border-radius: 12px !important;
                            box-shadow: 0 1px 4px rgba(0,0,0,0.06) !important;
                            overflow: hidden !important;
                        }

                        [class*='panel-header'],
                        [class*='PanelHeader'] {
                            background: #ffffff !important;
                            border-bottom: 1px solid #F1F5F9 !important;
                            padding: 8px 12px !important;
                        }

                        [class*='panel-title'],
                        [class*='PanelTitle'] {
                            color: #1E293B !important;
                            font-size: 12px !important;
                            font-weight: 600 !important;
                            font-family: Arial, Helvetica, sans-serif !important;
                        }

                        [class*='singlestat-panel'],
                        [class*='BigValue'],
                        [class*='stat-panel'] {
                            background: transparent !important;
                        }

                        @media print {
                            [class*='react-grid-item'] { break-inside: avoid; }
                        }
                    "
                });

                var pdfBytes = await page.PdfAsync(new PagePdfOptions
                {
                    Format              = PaperFormat.A4,
                    Landscape           = true,
                    PrintBackground     = true,
                    DisplayHeaderFooter = true,
                    PreferCSSPageSize   = false,
                    Scale               = 0.85f,
                    HeaderTemplate      =
                        $"<div style='width:100%;font-family:Arial,Helvetica,sans-serif;font-size:9px;padding:4px 12mm 0;display:flex;align-items:center;justify-content:space-between;border-bottom:2px solid #16a34a;'>" +
                        $"<span style='color:#14532D;font-weight:700;font-size:10px;letter-spacing:0.3px;'>KTC MONITORING</span>" +
                        $"<span style='color:#475569;'>{HtmlEncode(title)}</span>" +
                        $"<span style='color:#94A3B8;'>{HtmlEncode(periodLabel)}</span>" +
                        $"</div>",
                    FooterTemplate      =
                        $"<div style='width:100%;font-family:Arial,Helvetica,sans-serif;font-size:8px;padding:0 12mm 4px;display:flex;align-items:center;justify-content:space-between;border-top:1px solid #E2E8F0;'>" +
                        $"<span style='color:#94A3B8;'>Confidentiel &#8212; Usage interne KTC</span>" +
                        $"<span style='color:#475569;'>Page <span class='pageNumber'></span> / <span class='totalPages'></span></span>" +
                        $"<span style='color:#94A3B8;'>G&#233;n&#233;r&#233; le {HtmlEncode(generatedAt)}</span>" +
                        $"</div>",
                    Margin = new Margin
                    {
                        Top    = "14mm",
                        Right  = "8mm",
                        Bottom = "12mm",
                        Left   = "8mm"
                    }
                });

                return File(pdfBytes, "application/pdf", $"ktc-dashboard-{slug}-{DateTime.Now:yyyyMMdd-HHmm}.pdf");
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "PDF export failed", detail = ex.Message });
            }
        }

        private static string FormatPeriod(string from, string to)
        {
            var fromLabel = from switch
            {
                "now-24h" => "Dernières 24 heures",
                "now-7d"  => "7 derniers jours",
                "now-30d" => "30 derniers jours",
                "now-1y"  => "12 derniers mois",
                _         => TryFormatDate(from)
            };

            return to == "now" && from.StartsWith("now-")
                ? fromLabel
                : $"{fromLabel} → {(to == "now" ? "aujourd’hui" : TryFormatDate(to))}";
        }

        private static string TryFormatDate(string value) =>
            DateTime.TryParse(value, out var dt) ? dt.ToString("dd/MM/yyyy") : value;

        private static string HtmlEncode(string value) =>
            System.Net.WebUtility.HtmlEncode(value);

        private static string JsStringLiteral(string value) =>
            "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "") + "\"";
    }
}
