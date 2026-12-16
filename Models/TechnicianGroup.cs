using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace AirConServicingManagementSystem.Models;

public partial class TechnicianGroup
{
    [Key]
    public int GroupId { get; set; }

    public int ShopId { get; set; }

    [StringLength(100)]
    public string GroupName { get; set; } = null!;

    [StringLength(255)]
    public string? Description { get; set; }

    public bool IsActive { get; set; }

    public bool IsDeleted { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime CreatedAt { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime? UpdatedAt { get; set; }

    [StringLength(500)]
    public string? AvatarUrl { get; set; }

    [StringLength(500)]
    public string? CoverUrl { get; set; }

    [InverseProperty("Group")]
    public virtual ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();

    [ForeignKey("ShopId")]
    [InverseProperty("TechnicianGroups")]
    public virtual Shop Shop { get; set; } = null!;

    [InverseProperty("Group")]
    public virtual ICollection<Technician> Technicians { get; set; } = new List<Technician>();

    [InverseProperty("Group")]
    public virtual ICollection<User> Users { get; set; } = new List<User>();
}
