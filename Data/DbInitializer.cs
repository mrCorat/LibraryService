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
        
        await context.Database.MigrateAsync();

        var passwordHasher = new PasswordHasher<User>();

        if (!await context.Users.AnyAsync(u => u.Role == UserRole.LIBRARIAN))
        {
            var librarian = new User
            {
                Email = "librarian@library.com",
                Name = "Главный Библиотекарь",
                Role = UserRole.LIBRARIAN,
                IsActive = true
            };
            librarian.PasswordHash = passwordHasher.HashPassword(librarian, "LibrarianPassword123!");
            context.Users.Add(librarian);
        }

        if (!await context.Categories.AnyAsync())
        {
            context.Categories.AddRange(
                new Category { Name = "Фантастика" },
                new Category { Name = "Научная литература" }
            );
        }

        if (!await context.Authors.AnyAsync())
        {
            context.Authors.AddRange(
                new Author { Name = "Дж. Р. Р. Толкин", Bio = "Английский писатель" },
                new Author { Name = "Айзек Азимов", Bio = "Писатель-фантаст" }
            );
        }

        await context.SaveChangesAsync();
    }
}
