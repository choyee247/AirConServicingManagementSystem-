using System;

namespace AirConServicingManagementSystem.Models
{
    public class TechnicianProfileVM
    {
        public int GroupId { get; set; }
        public string? GroupName { get; set; }
        public string? ShopName { get; set; }
        public string? Description { get; set; }
        public string? CoverUrl { get; set; }
        public string? AvatarUrl { get; set; }
        public DateTime? CreatedAt { get; set; }
        public DateTime CurrentDateTime { get; set; }
        public int TotalMembers { get; set; }
        public int AvailableMembers { get; set; }
        public List<Technician> Members { get; set; } = new();
    }
}