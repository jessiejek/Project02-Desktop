//JJQR - AI (2026-11-29) - why: owner: "the printing on prescriptions should follow what I put first... they get shuffled". Medicines entered Z, A, M must be saved, reloaded and PRINTED as Z, A, M (fake patient and fake drugs only).
using ClinicApp.Domain.Enums;
using ClinicApp.Infrastructure;
using ClinicNode.Core.Clinical;
using RxLine = ClinicNode.Core.Clinical.RxLine;
using ClinicNode.Core.Patients;
using ClinicNode.Core.Printing;
using ClinicNode.Core.Visits;
using ClinicNode.Core;
using Microsoft.EntityFrameworkCore;
using ClinicApp.Domain.Entities;

namespace ClinicNode.Tests.Printing;

public class RxEntryOrderTests
{
    static RxLine Med(string name) => new() { GenericName = name, Dosage = "500MG", Quantity = "10", Instruction = "1 TAB ONCE A DAY", Route = "PO", Indication = "TEST" };

    static string[] PrintedOrder(string html, params string[] names) => names.OrderBy(n => html.IndexOf(n, StringComparison.Ordinal)).ToArray();

    static async Task<(TestHost Host, Guid BookingId)> StartAsync()
    {
        var host = await TestHost.StartAsync();
        var session = await host.LoginDoctorAsync();
        var patient = await host.Get<IPatientService>().CreateAsync(new NewPatientRequest("Test", "Patient", new DateOnly(1990, 1, 1), SexType.Female));
        var bookingId = await host.Get<IVisitStarter>().StartWalkInConsultAsync(patient.PatientId, session.DoctorId!.Value, null);
        return (host, bookingId);
    }

    [Fact]
    public async Task Medicines_entered_Z_A_M_are_saved_reloaded_and_printed_as_Z_A_M_and_follow_an_amend()
    {
        var (host, bookingId) = await StartAsync();
        await using var _ = host;
        var consults = host.Get<IConsultationService>();
        var factory = host.Get<IDbContextFactory<ClinicAppDbContext>>();
        var print = new ClinicFormsPrintDocumentFactory(factory);

        var draft = (await consults.LoadByBookingAsync(bookingId)).Draft;
        draft.ChiefComplaint = "Cough";
        draft.Prescriptions.AddRange([Med("ZINC TESTMED"), Med("AMOXICILLIN TESTMED"), Med("METFORMIN TESTMED")]);
        var saved = await consults.SaveDraftAsync(draft);
        Assert.True(saved.Succeeded, saved.Error);

        // each saved line has its own time (this is what keeps the order in the database)
        await using (var db = await factory.CreateDbContextAsync())
        {
            var times = (await db.PrescriptionLineItems.AsNoTracking().ToListAsync()).Select(l => l.CreatedAt).ToList();
            Assert.Equal(3, times.Distinct().Count());
        }

        // reload into the consultation page
        var reloaded = (await consults.LoadByBookingAsync(bookingId)).Draft;
        Assert.Equal(["ZINC TESTMED", "AMOXICILLIN TESTMED", "METFORMIN TESTMED"], reloaded.Prescriptions.Select(p => p.GenericName).ToArray());

        // print
        var doc = await print.PrescriptionAsync(bookingId);
        Assert.Equal(["ZINC TESTMED", "AMOXICILLIN TESTMED", "METFORMIN TESTMED"], PrintedOrder(doc.Html, "ZINC TESTMED", "AMOXICILLIN TESTMED", "METFORMIN TESTMED"));

        // an amend (new order, one removed, one added) is kept too
        reloaded.Prescriptions.Clear();
        reloaded.Prescriptions.AddRange([Med("METFORMIN TESTMED"), Med("ZINC TESTMED"), Med("CETIRIZINE TESTMED"), Med("AMOXICILLIN TESTMED")]);
        Assert.True((await consults.SaveDraftAsync(reloaded)).Succeeded);
        var again = (await consults.LoadByBookingAsync(bookingId)).Draft;
        Assert.Equal(["METFORMIN TESTMED", "ZINC TESTMED", "CETIRIZINE TESTMED", "AMOXICILLIN TESTMED"], again.Prescriptions.Select(p => p.GenericName).ToArray());
        var doc2 = await print.PrescriptionAsync(bookingId);
        Assert.Equal(["METFORMIN TESTMED", "ZINC TESTMED", "CETIRIZINE TESTMED", "AMOXICILLIN TESTMED"], PrintedOrder(doc2.Html, "METFORMIN TESTMED", "ZINC TESTMED", "CETIRIZINE TESTMED", "AMOXICILLIN TESTMED"));
    }

    [Fact]
    public async Task Rows_that_arrive_in_another_database_order_by_sync_are_still_printed_by_their_time()
    {
        var (host, bookingId) = await StartAsync();
        await using var _ = host;
        var consults = host.Get<IConsultationService>();
        var factory = host.Get<IDbContextFactory<ClinicAppDbContext>>();
        var draft = (await consults.LoadByBookingAsync(bookingId)).Draft;
        draft.Prescriptions.Add(Med("SEED TESTMED"));
        Assert.True((await consults.SaveDraftAsync(draft)).Succeeded);

        var entered = new[] { "ZINC TESTMED", "AMOXICILLIN TESTMED", "METFORMIN TESTMED" };
        var t0 = DateTimeOffset.UtcNow;
        await using (var db = await factory.CreateDbContextAsync())
        {
            var gid = (await db.PrescriptionGroups.AsNoTracking().SingleAsync(g => g.BookingId == bookingId)).GroupId;
            db.PrescriptionLineItems.RemoveRange(await db.PrescriptionLineItems.Where(l => l.GroupId == gid).ToListAsync());
            // physically inserted last-first, with ids that sort the other way round (what a pull from the cloud can look like)
            for (var i = entered.Length - 1; i >= 0; i--)
                db.PrescriptionLineItems.Add(new PrescriptionLineItem
                {
                    Id = new Guid($"0000000{entered.Length - i}-0000-0000-0000-000000000000"), GroupId = gid, MedicineId = Guid.NewGuid(),
                    GenericName = entered[i], Dosage = "1 mg", Quantity = "1", CreatedAt = t0.AddMilliseconds(i),
                });
            await db.SaveChangesAsync();
        }
        Assert.Equal(entered, (await consults.LoadByBookingAsync(bookingId)).Draft.Prescriptions.Select(p => p.GenericName).ToArray());
        var doc = await new ClinicFormsPrintDocumentFactory(factory).PrescriptionAsync(bookingId);
        Assert.Equal(entered, PrintedOrder(doc.Html, entered));
    }
}
//JJQR - END
