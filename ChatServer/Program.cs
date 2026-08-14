using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.Http;
using System.Text.Json;

namespace ChatServer
{
    public class Program
    {
        public static void Main(string[] args)
        {
            // ==== Homework 4: HTTP Server & Administration ====
            var builder = WebApplication.CreateBuilder(args);
            builder.Services.AddSingleton<ChatService>();
            
            var app = builder.Build();

            // Start TCP and UDP servers in background
            var chatService = app.Services.GetRequiredService<ChatService>();
            Task.Run(() => chatService.StartTcpServerAsync());
            Task.Run(() => chatService.StartUdpServerAsync());

            app.MapGet("/", () => "Chat Server is running");

            // REST Endpoint: Get active users count
            app.MapGet("/api/stats/users", (ChatService chat) => 
            {
                return Results.Ok(new { OnlineUsers = chat.GetOnlineUsersCount() });
            });

            // REST Endpoint: Get total messages count
            app.MapGet("/api/stats/messages", (ChatService chat) => 
            {
                return Results.Ok(new { TotalMessages = chat.GetTotalMessagesCount() });
            });

            // REST Endpoint: Get full statistics
            app.MapGet("/api/stats", (ChatService chat) => 
            {
                return Results.Ok(new 
                {
                    OnlineUsers = chat.GetOnlineUsersCount(),
                    TotalMessages = chat.GetTotalMessagesCount(),
                    Uptime = chat.GetUptime()
                });
            });

            app.Run();
        }
    }
}
