using LibraryService.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LibraryService.Data;

public static class DbInitializer
{
    public static async Task InitializeAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();

        await context.Database.MigrateAsync();

        if (!await context.Categories.AnyAsync())
        {
            context.Categories.AddRange(
                new Category { Name = "Фантастика" },
                new Category { Name = "Детектив" },
                new Category { Name = "Классика" }
            );
            await context.SaveChangesAsync();
        }

        if (!await context.Authors.AnyAsync())
        {
            context.Authors.AddRange(
                new Author { Name = "Дж. Р. Р. Толкин", Bio = "Английский писатель" },
                new Author { Name = "Айзек Азимов", Bio = "Американский писатель-фантаст" }
            );
            await context.SaveChangesAsync();
        }

        if (!await context.Users.AnyAsync(u => u.Email == "lib@example.com"))
        {
            var librarian = new User
            {
                Email = "lib@example.com",
                Name = "Chief Librarian",
                Role = UserRole.LIBRARIAN,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };
            librarian.PasswordHash = passwordHasher.HashPassword(librarian, "Password123!");
            context.Users.Add(librarian);
            await context.SaveChangesAsync();
        }
    }
}
