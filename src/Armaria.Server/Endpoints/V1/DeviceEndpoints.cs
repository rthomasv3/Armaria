using System.Collections.Generic;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1.Requests;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Logging.Abstractions;
using Armaria.Server.Services;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Endpoints.V1;

// Your own devices (Settings -> Devices): list, rename, remove, and e-readers' device
// passwords (add one, give one a new password). Only ever the signed-in user's; another
// user's device is a 404.
public static class DeviceEndpoints
{
    public static void MapDeviceEndpoints(this WebApplication app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/devices/v1");
        group.MapGet("", ListDevices);
        group.MapPut("/{id:long}", RenameDevice);
        group.MapDelete("/{id:long}", RemoveDevice);
        group.MapPost("/ereaders", AddEReader);
        group.MapPost("/{id:long}/password", NewPassword);
    }

    // GET /api/devices/v1 - this device first, then the most recently used.
    public static IResult ListDevices(IDeviceService devices, CurrentSession current)
    {
        List<DeviceDetailsResponse> items = new List<DeviceDetailsResponse>();
        DeviceDetailsResponse here = null;
        foreach (DeviceSummaryData device in devices.ListDevices(current.User))
        {
            DeviceDetailsResponse item = ToResponse(device.Id, device.Name, device.Type, device.CreatedAt, device.LastUsedAt, device.SignedIn);
            item.Current = device.Id == current.Device.Id;
            if (item.Current)
            {
                here = item;
            }
            else
            {
                items.Add(item);
            }
        }
        if (here != null)
        {
            items.Insert(0, here);
        }
        return Results.Ok(new ListDevicesResponse { Devices = items });
    }

    // PUT /api/devices/v1/{id} {name} - 204. The name stays when the device signs in again.
    public static IResult RenameDevice(long id, RenameDeviceRequest request, IDeviceService devices, CurrentSession current)
    {
        IResult result;
        switch (devices.RenameDevice(current.User, id, request.Name))
        {
            case DeviceStatus.Success:
                result = Results.NoContent();
                break;
            case DeviceStatus.InvalidName:
                result = InvalidName();
                break;
            default:
                result = ApiProblems.NotFound();
                break;
        }
        return result;
    }

    // POST /api/devices/v1/ereaders {name} - 201 { device, password }: a new e-reader and its
    // device password, which is never shown again.
    public static IResult AddEReader(AddEReaderRequest request, IDeviceService devices, ILogService log, CurrentSession current)
    {
        IResult result = InvalidName();
        if (devices.AddEReader(current.User, request.Name, out DeviceData device, out string password) == DeviceStatus.Success)
        {
            log.Info($"{current.User.Username} added the e-reader \"{device.Name}\"");
            result = Results.Created($"/api/devices/v1/{device.Id}", new DevicePasswordResponse
            {
                Device = ToResponse(device.Id, device.Name, device.Type, device.CreatedAt, device.LastUsedAt, true),
                Password = password,
            });
        }
        return result;
    }

    // POST /api/devices/v1/{id}/password - 200 { device, password }: a fresh password for an
    // e-reader (a lost one); the old one stops working at once. 400 not-an-ereader for an app.
    public static IResult NewPassword(long id, IDeviceService devices, ILogService log, CurrentSession current)
    {
        IResult result;
        switch (devices.NewPassword(current.User, id, out DeviceData device, out string password))
        {
            case DeviceStatus.Success:
                log.Info($"{current.User.Username} gave the e-reader \"{device.Name}\" a new password");
                result = Results.Ok(new DevicePasswordResponse
                {
                    Device = ToResponse(device.Id, device.Name, device.Type, device.CreatedAt, device.LastUsedAt, true),
                    Password = password,
                });
                break;
            case DeviceStatus.NotAnEReader:
                result = ApiProblems.Create(StatusCodes.Status400BadRequest, "not-an-ereader",
                    "Only e-readers have device passwords; apps sign in with your own password.");
                break;
            default:
                result = ApiProblems.NotFound();
                break;
        }
        return result;
    }

    private static DeviceDetailsResponse ToResponse(long id, string name, DeviceType type, long createdAt, long? lastUsedAt, bool signedIn)
    {
        return new DeviceDetailsResponse
        {
            Id = id,
            Name = name,
            Type = type == DeviceType.EReader ? "ereader" : "app",
            CreatedAt = createdAt,
            LastUsedAt = lastUsedAt,
            SignedIn = signedIn,
        };
    }

    private static IResult InvalidName()
    {
        return ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-device-name",
            $"Device names need 1 to {AccountRules.MaxDeviceNameLength} characters.");
    }

    // DELETE /api/devices/v1/{id} - 204. Signs it out and forgets it, with its reading
    // settings; its reading history stays (as a removed device). Removing the device you're
    // on signs you out here too (the cookie is cleared).
    public static IResult RemoveDevice(long id, IDeviceService devices, ILogService log, CurrentSession current, HttpContext context)
    {
        IResult result = ApiProblems.NotFound();
        if (devices.RemoveDevice(current.User, id, out string name) == DeviceStatus.Success)
        {
            bool here = id == current.Device.Id;
            log.Info($"{current.User.Username} removed the device \"{name}\"{(here ? " they were using" : "")}");
            if (here)
            {
                SessionCookie.Clear(context);
            }
            result = Results.NoContent();
        }
        return result;
    }
}
