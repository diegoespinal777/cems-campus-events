using Cems.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Cems.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    // Case-insensitive collation: "Music" and "music" collide on the unique index (BR-CAT-001).
    public const string CategoryNameCollation = "SQL_Latin1_General_CP1_CI_AS";

    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
    {
    }

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Event> Events => Set<Event>();

    public DbSet<Registration> Registrations => Set<Registration>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(user => user.DisplayName).IsRequired().HasMaxLength(100);
        });

        modelBuilder.Entity<Category>(entity =>
        {
            entity.Property(category => category.Name)
                .IsRequired()
                .HasMaxLength(100)
                .UseCollation(CategoryNameCollation);

            entity.HasIndex(category => category.Name).IsUnique();
        });

        modelBuilder.Entity<Event>(entity =>
        {
            entity.Property(eventItem => eventItem.Title).IsRequired().HasMaxLength(200);
            entity.Property(eventItem => eventItem.Description).IsRequired().HasMaxLength(4000);
            entity.Property(eventItem => eventItem.Location).IsRequired().HasMaxLength(200);

            entity.HasOne(eventItem => eventItem.Category)
                .WithMany(category => category.Events)
                .HasForeignKey(eventItem => eventItem.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(eventItem => eventItem.Organizer)
                .WithMany(user => user.OrganizedEvents)
                .HasForeignKey(eventItem => eventItem.OrganizerId)
                .OnDelete(DeleteBehavior.Restrict);

            // Supports the public catalog predicate and chronological ordering.
            entity.HasIndex(eventItem => new { eventItem.Status, eventItem.StartDateTime });
            entity.HasIndex(eventItem => eventItem.OrganizerId);

            entity.ToTable("Events", table =>
            {
                table.HasCheckConstraint("CK_Events_StartBeforeEnd", "[StartDateTime] < [EndDateTime]");
                table.HasCheckConstraint("CK_Events_CapacityPositive", "[Capacity] > 0");
            });
        });

        modelBuilder.Entity<Registration>(entity =>
        {
            entity.HasOne(registration => registration.User)
                .WithMany(user => user.Registrations)
                .HasForeignKey(registration => registration.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(registration => registration.Event)
                .WithMany(eventItem => eventItem.Registrations)
                .HasForeignKey(registration => registration.EventId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(registration => registration.EventId);

            // Defense in depth for FR-REG-003 / BR-REG-002: the database itself rejects duplicates.
            entity.HasIndex(registration => new { registration.UserId, registration.EventId }).IsUnique();
        });
    }
}
