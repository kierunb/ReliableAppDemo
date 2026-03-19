using System.ComponentModel.DataAnnotations;

namespace Relecloud.Web.Models.Search
{
    public class SearchRequest
    {
        public const int PageSize = 5;

        [Range(0, int.MaxValue)]
        public int CurrentPage { get; set; }

        [StringLength(100)]
        public string Query { get; set; } = string.Empty;
        [StringLength(50)]
        public string SortOn { get; set; } = string.Empty;
        public bool SortDescending { get; set; }
        [StringLength(50)]
        public string PriceRange { get; set; } = string.Empty;
        [StringLength(50)]
        public string Genre { get; set; } = string.Empty;
        [StringLength(50)]
        public string Location { get; set; } = string.Empty;

        public SearchRequest Clone()
        {
            return new SearchRequest
            {
                Query = this.Query,
                SortOn = this.SortOn,
                SortDescending = this.SortDescending,
                PriceRange = this.PriceRange,
                Genre = this.Genre,
                Location = this.Location
            };
        }
    }
}