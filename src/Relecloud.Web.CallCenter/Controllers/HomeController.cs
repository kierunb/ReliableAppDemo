using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;

namespace Relecloud.Web.CallCenter.Controllers
{
    public class HomeController : Controller
    {
        private readonly IConfiguration _config;

        public HomeController(IConfiguration config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
        }

        [OutputCache(PolicyName = "Home")]
        public IActionResult Index()
        {
            return View();
        }

        // Skipped: error responses must reflect current request state.
        public IActionResult Error(string message)
        {
            ViewBag.Message = message;
            return View();
        }
    }
}