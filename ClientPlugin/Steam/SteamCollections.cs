using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using Sandbox.Engine.Networking;
using Steamworks;

namespace PolarsModProfiles.Steam;

// Creates and fills Steam Workshop collections under the player's Steam account. Uses
// Steamworks.NET from the game's Bin64, as the game itself does (MySteamWorkshopItemPublisher).
// The game initialises Steam and pumps its callbacks every frame (MySteamService.Update ->
// SteamAPI.RunCallbacks), so call results arrive on the main thread.
//
// Steam documents (ISteamUGC::AddDependency): if the parent item is a collection, the child is
// added to that collection. Creating a collection with CreateItem(k_EWorkshopFileTypeCollection)
// is not documented; it was tested in game on 2026-11-30 (Steam created an item of type
// collection, which was then deleted).
internal static class SteamCollections
{
    public const string LinkPrefix = "https://steamcommunity.com/sharedfiles/filedetails/?id=";

    private static readonly Regex IdInLink = new Regex(@"[?&]id=(\d+)", RegexOptions.Compiled);
    private static readonly Regex BareId = new Regex(@"^\s*(\d{4,20})\s*$", RegexOptions.Compiled);

    // A CallResult must not be re-armed with Set() from inside its own handler: Steamworks.NET's
    // CallbackDispatcher.RunFrame calls OnRunCallResult and then SetUnregistered(), which resets
    // the handle that Set() just stored, so the next answer would be ignored. Every request
    // therefore gets its own CallResult (verified in the Steamworks.NET 20.1 in Bin64).
    // The current one is kept here so it is not garbage collected while in flight.
    private static readonly List<IDisposable> InFlight = new List<IDisposable>();

    private static int run;

    public static bool Busy { get; private set; }

    // Null if Steam can be used now, otherwise the reason it cannot.
    public static string CheckSteam()
    {
        try
        {
            if (!MyGameService.IsActive || !MyGameService.IsOnline)
                return "Steam is not available. Check that Steam is running and online.";
            SteamUtils.GetAppID(); // throws if the Steam API is not initialised
            return null;
        }
        catch (Exception e)
        {
            Log.Error("Steam API not available", e);
            return "Steam is not available. See the game log.";
        }
    }

    // A collection link (https://steamcommunity.com/sharedfiles/filedetails/?id=...) or a bare ID.
    public static bool TryParseId(string text, out ulong id)
    {
        id = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var match = IdInLink.Match(text);
        if (!match.Success)
            match = BareId.Match(text);

        return match.Success
               && ulong.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out id)
               && id != 0;
    }

    // Stops the running operation: pending answers are dropped. Work already done on Steam
    // stays (mods already added, a collection already created). Returns false if idle.
    public static bool Cancel()
    {
        if (!Busy)
            return false;

        run++;
        DisposeInFlight();
        Busy = false;
        return true;
    }

    // Sends one request with a fresh CallResult. The handler is skipped if the operation was
    // cancelled in the meantime, and any exception in it is passed to onError.
    private static void Request<T>(SteamAPICall_t call, int forRun, Action<T, bool> handler, Action<Exception> onError)
    {
        var callResult = CallResult<T>.Create();
        DisposeInFlight(); // the previous request has already delivered its answer
        InFlight.Add(callResult);

        callResult.Set(call, (answer, ioFailure) =>
        {
            if (forRun != run)
                return; // cancelled

            try
            {
                handler(answer, ioFailure);
            }
            catch (Exception e)
            {
                onError(e);
            }
        });
    }

    private static void DisposeInFlight()
    {
        foreach (var item in InFlight)
            item.Dispose();
        InFlight.Clear();
    }

    private static int Start()
    {
        if (Busy)
            throw new InvalidOperationException("A Steam request is already running.");

        Busy = true;
        return ++run;
    }

    #region Fill

    public sealed class FillResult
    {
        public int Added;
        public readonly List<string> Failures = new List<string>();
    }

    // Adds each mod to the collection, one request at a time. progress(done, total) is called
    // after each answer; done is called once at the end. All callbacks run on the main thread.
    public static void Fill(ulong collectionId, List<(ulong Id, string Name)> mods, Action<int, int> progress, Action<FillResult> done)
    {
        var thisRun = Start();
        var result = new FillResult();
        var index = 0;

        void Finish()
        {
            Busy = false;
            done(result);
        }

        void Failed(Exception e)
        {
            Log.Error("Steam collection fill failed", e);
            result.Failures.Add("Stopped by an error, see the game log");
            Finish();
        }

        void Next()
        {
            if (index >= mods.Count)
            {
                Finish();
                return;
            }

            var call = SteamUGC.AddDependency(new PublishedFileId_t(collectionId), new PublishedFileId_t(mods[index].Id));
            Request<AddUGCDependencyResult_t>(call, thisRun, OnAdded, Failed);
        }

        void OnAdded(AddUGCDependencyResult_t answer, bool ioFailure)
        {
            var mod = mods[index];
            if (!ioFailure && answer.m_eResult == EResult.k_EResultOK)
                result.Added++;
            else
                result.Failures.Add($"{mod.Name} ({(ioFailure ? "network error" : Describe(answer.m_eResult))})");

            index++;
            progress(index, mods.Count);
            Next();
        }

        try
        {
            Next();
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    #endregion

    #region Read

    public sealed class ReadResult
    {
        public readonly List<(ulong Id, string Title)> Mods = new List<(ulong Id, string Title)>();
        public int NotMods;      // blueprints, worlds, scripts, nested collections
        public int Unavailable;  // removed, private or hidden items
    }

    // Reads the mods in any collection the player can see (public, unlisted, or their own).
    // Read only: nothing is published. done(result, error): error is null on success.
    public static void ReadCollection(ulong collectionId, Action<ReadResult, string> done)
    {
        var thisRun = Start();
        var result = new ReadResult();
        PublishedFileId_t[] children = null;
        var page = 0;

        void Finish(string error)
        {
            Busy = false;
            done(result, error);
        }

        void Failed(Exception e)
        {
            Log.Error("Reading Steam collection failed", e);
            Finish("Stopped by an error. See the game log.");
        }

        // Step 1: the collection itself, with its child IDs.
        var query = default(UGCQueryHandle_t);

        void OnCollection(SteamUGCQueryCompleted_t completed, bool ioFailure)
        {
            try
            {
                if (ioFailure || completed.m_eResult != EResult.k_EResultOK || !SteamUGC.GetQueryUGCResult(query, 0, out var details))
                {
                    Finish($"Steam could not read the collection: {(ioFailure ? "network error" : Describe(completed.m_eResult))}.");
                    return;
                }

                if (details.m_eResult != EResult.k_EResultOK)
                {
                    Finish("The collection was not found, or it is private.");
                    return;
                }

                if (details.m_eFileType != EWorkshopFileType.k_EWorkshopFileTypeCollection)
                {
                    Finish("That link is not a Steam collection.");
                    return;
                }

                children = new PublishedFileId_t[details.m_unNumChildren];
                if (children.Length > 0 && !SteamUGC.GetQueryUGCChildren(query, 0, children, (uint)children.Length))
                {
                    Finish("Steam did not return the collection's items.");
                    return;
                }
            }
            finally
            {
                SteamUGC.ReleaseQueryUGCRequest(query);
            }

            NextPage();
        }

        // Step 2: titles and tags of the items, one page of up to 50 at a time.
        void NextPage()
        {
            var start = page * (int)Constants.kNumUGCResultsPerPage;
            if (start >= children.Length)
            {
                Finish(null);
                return;
            }

            var count = Math.Min((int)Constants.kNumUGCResultsPerPage, children.Length - start);
            var batch = new PublishedFileId_t[count];
            Array.Copy(children, start, batch, 0, count);

            var pageQuery = SteamUGC.CreateQueryUGCDetailsRequest(batch, (uint)count);
            Request<SteamUGCQueryCompleted_t>(SteamUGC.SendQueryUGCRequest(pageQuery), thisRun, (completed, ioFailure) =>
            {
                try
                {
                    if (ioFailure || completed.m_eResult != EResult.k_EResultOK)
                    {
                        result.Unavailable += count;
                    }
                    else
                    {
                        for (uint i = 0; i < completed.m_unNumResultsReturned; i++)
                        {
                            if (!SteamUGC.GetQueryUGCResult(pageQuery, i, out var item) || item.m_eResult != EResult.k_EResultOK)
                                result.Unavailable++;
                            else if (item.m_eFileType == EWorkshopFileType.k_EWorkshopFileTypeCollection || !HasTag(item.m_rgchTags, MySteamConstantsTagMods))
                                result.NotMods++;
                            else
                                result.Mods.Add(((ulong)item.m_nPublishedFileId, item.m_rgchTitle));
                        }

                        result.Unavailable += count - (int)completed.m_unNumResultsReturned;
                    }
                }
                finally
                {
                    SteamUGC.ReleaseQueryUGCRequest(pageQuery);
                }

                page++;
                NextPage();
            }, Failed);
        }

        try
        {
            query = SteamUGC.CreateQueryUGCDetailsRequest(new[] { new PublishedFileId_t(collectionId) }, 1);
            SteamUGC.SetReturnChildren(query, true);
            Request<SteamUGCQueryCompleted_t>(SteamUGC.SendQueryUGCRequest(query), thisRun, OnCollection, Failed);
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    // The game's Workshop tag for mods (MySteamConstants.TAG_MODS).
    private static string MySteamConstantsTagMods => VRage.Game.MySteamConstants.TAG_MODS;

    private static bool HasTag(string tags, string tag)
    {
        if (string.IsNullOrEmpty(tags))
            return false;

        foreach (var part in tags.Split(','))
            if (string.Equals(part.Trim(), tag, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    #endregion

    #region Create

    // Creates an empty collection with a title, description and visibility. done(id, error):
    // id is the new collection on success, otherwise error says why. If the title or visibility
    // cannot be set, the half-made item is deleted so no untitled collection is left behind.
    public static void CreateCollection(string title, string description, ERemoteStoragePublishedFileVisibility visibility, Action<ulong, string> done)
    {
        var thisRun = Start();
        var appId = SteamUtils.GetAppID();

        void Finish(ulong id, string error)
        {
            Busy = false;
            done(id, error);
        }

        void Failed(Exception e)
        {
            Log.Error("Steam collection create failed", e);
            Finish(0, "Stopped by an error. See the game log.");
        }

        void OnCreated(CreateItemResult_t created, bool ioFailure)
        {
            if (ioFailure || created.m_eResult != EResult.k_EResultOK)
            {
                Finish(0, $"Steam did not create the collection: {(ioFailure ? "network error" : Describe(created.m_eResult))}.");
                return;
            }

            var itemId = created.m_nPublishedFileId;
            Log.Info($"Created Steam collection {itemId}");

            var update = SteamUGC.StartItemUpdate(appId, itemId);
            var ok = SteamUGC.SetItemTitle(update, title)
                     & SteamUGC.SetItemDescription(update, description ?? "")
                     & SteamUGC.SetItemVisibility(update, visibility);
            if (!ok)
            {
                DeleteAfterFailure(itemId, "Steam would not accept the title, description or visibility.");
                return;
            }

            Request<SubmitItemUpdateResult_t>(SteamUGC.SubmitItemUpdate(update, null), thisRun, (submitted, submitIoFailure) =>
            {
                if (submitIoFailure || submitted.m_eResult != EResult.k_EResultOK)
                {
                    DeleteAfterFailure(itemId, $"Steam did not save the collection's title: {(submitIoFailure ? "network error" : Describe(submitted.m_eResult))}.");
                    return;
                }

                if (submitted.m_bUserNeedsToAcceptWorkshopLegalAgreement || created.m_bUserNeedsToAcceptWorkshopLegalAgreement)
                    Log.Info("Steam reports that the Workshop legal agreement still needs to be accepted");

                Finish((ulong)itemId, null);
            }, Failed);
        }

        void DeleteAfterFailure(PublishedFileId_t itemId, string reason)
        {
            Request<DeleteItemResult_t>(SteamUGC.DeleteItem(itemId), thisRun, (deleted, deleteIoFailure) =>
            {
                var cleanup = !deleteIoFailure && deleted.m_eResult == EResult.k_EResultOK
                    ? "The unfinished collection was deleted."
                    : $"The unfinished collection could not be deleted. Delete it on the Steam website: {LinkPrefix}{itemId}";
                Finish(0, reason + "\n" + cleanup);
            }, Failed);
        }

        try
        {
            Request<CreateItemResult_t>(SteamUGC.CreateItem(appId, EWorkshopFileType.k_EWorkshopFileTypeCollection), thisRun, OnCreated, Failed);
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    #endregion

    private static string Describe(EResult result)
    {
        switch (result)
        {
            case EResult.k_EResultAccessDenied: return "access denied, the collection must be yours";
            case EResult.k_EResultFileNotFound: return "not found";
            case EResult.k_EResultInvalidParam: return "not allowed";
            case EResult.k_EResultLimitExceeded: return "limit exceeded";
            case EResult.k_EResultTimeout: return "timed out";
            case EResult.k_EResultNotLoggedOn: return "not logged on to Steam";
            default: return result.ToString();
        }
    }
}
