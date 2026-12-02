using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace AirConServicingManagementSystem.Models;

public partial class Shop
{
    [Key]
    public int ShopId { get; set; }

    [StringLength(150)]
    public string ShopName { get; set; } = null!;

    [StringLength(100)]
    public string? OwnerName { get; set; }

    [StringLength(20)]
    public string? PhoneNumber { get; set; }

    [StringLength(150)]
    public string? Email { get; set; }

    [StringLength(255)]
    public string? Address { get; set; }

    public bool IsActive { get; set; }

    public bool IsDeleted { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime CreatedAt { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime? UpdatedAt { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime? DeletedAt { get; set; }

    public int MaxGroupAccounts { get; set; }

    public int MaxMembersPerGroup { get; set; }

    [InverseProperty("Shop")]
    public virtual ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();

    [InverseProperty("Shop")]
    public virtual ICollection<ServiceRecord> ServiceRecords { get; set; } = new List<ServiceRecord>();

    [InverseProperty("Shop")]
    public virtual ICollection<TechnicianGroup> TechnicianGroups { get; set; } = new List<TechnicianGroup>();

    [InverseProperty("Shop")]
    public virtual ICollection<Technician> Technicians { get; set; } = new List<Technician>();

    [InverseProperty("Shop")]
    public virtual ICollection<User> Users { get; set; } = new List<User>();
}
