using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetPlatform.API.ViewModels;
using VetPlatform.Application.Features.Clinical;
using VetPlatform.Application.Features.Scheduling;
using VetPlatform.Infrastructure.Security;

namespace VetPlatform.API.Controllers;

[Authorize(Policy = AuthorizationPolicies.RequirePetOwner)]
public class MyRemindersController(IReminderService reminders, IClinicalService clinical) : MvcControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var model = new MyRemindersViewModel();
        await PopulateAsync(model, ct);
        return View(model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Schedule([Bind("PetId,Reason,CareAt")] MyRemindersViewModel model, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            DateTimeOffset at;
            try
            {
                at = new DateTimeOffset(DateTime.SpecifyKind(model.CareAt!.Value, DateTimeKind.Unspecified), TimeSpan.FromHours(-6));
            }
            catch (ArgumentException)
            {
                ModelState.AddModelError(nameof(model.CareAt), "Selecciona una fecha y hora válidas.");
                await PopulateAsync(model, ct);
                return View("Index", model);
            }
            var result = await reminders.ScheduleCareAsync(new(model.PetId!.Value, model.Reason, at), ct);
            if (result.Success)
            {
                TempData["SuccessMessage"] = "Cuidado programado. Podrás consultar su recordatorio en esta pantalla.";
                return RedirectToAction(nameof(Index));
            }
            AddErrors(result);
        }
        await PopulateAsync(model, ct);
        return View("Index", model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct)
    {
        var result = await reminders.CancelCareAsync(id, ct);
        if (result.Success)
        {
            TempData["SuccessMessage"] = "Recordatorio del cuidado cancelado.";
            return RedirectToAction(nameof(Index));
        }
        AddErrors(result);
        var model = new MyRemindersViewModel();
        await PopulateAsync(model, ct);
        return View("Index", model);
    }

    private async Task PopulateAsync(MyRemindersViewModel model, CancellationToken ct)
    {
        var pets = await clinical.GetMyPetsAsync(ct);
        if (pets.Success) model.Pets = pets.Value!; else AddErrors(pets);
        var items = await reminders.GetMineAsync(ct);
        if (items.Success) model.Reminders = items.Value!; else AddErrors(items);
    }
}
