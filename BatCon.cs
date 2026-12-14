// BatCon.cs -- batch conversion between any two formats the Homer kit converts.
//
// A HOMER LAUNCHPAD APP, made with newHomerApp from HomerDev's templates and built
// against the installed kit, never a copy of it. Every conversion is the kit's
// Conversion.convert, the one technique every Homer app uses.
//
// THE DIALOG IS THE KIT'S LAUNCH DIALOG (23 October 2026, help\LaunchDialog.md in
// HomerDev), the one every Homer launch app shows, in the order Tab moves through it:
//   Source paths            text box  &Source paths            paths, or /source <path>
//   Browse local source     button    &Browse local source     picks a folder of files
//   Target format           list      &Target format           /to <extension>, -t
//   Output directory        text box  &Output directory        /output-directory, -o
//   Choose output directory button    &Choose output directory
//   Force replacements      check     &Force replacements      /force-replacements, -f
//   Use configuration       check     &Use configuration       /use-configuration, -u
//   View output directory   check     &View output directory   /view-output-directory, -v
//   Default settings, Help  buttons                            /default-settings, -d
//   OK and Cancel, alone at the bottom right.
// Target format is BatCon's own control, in the band after the source. Logging is
// automatic: every run writes %LOCALAPPDATA%\BatCon\logs\BatCon-yyyyMMdd-HHmmss.log,
// and the Help box says so. Every run ends with the Results box, then BatCon closes.
//
// THE DEFAULTS ARE DELIBERATE, as in 2htm: Source files starts at your Documents
// folder; Output directory is derived from the source -- the folder itself, or the
// folder of a single file or pattern -- and follows the source while it still mirrors
// it, until you choose another. Blank means beside each source.
//
// THE TARGET LIST IS THE TWELVE FORMATS THE AUTHOR CHOSE (23 October 2026), csv, db,
// docx, epub, htm, inix, md, pdf, pptx, tsv, txt and xlsx, each named as the kit names
// it and sorted by that name, so it never changes under the cursor. A source whose type
// does not convert to the target is skipped, said once per type with the reason, and
// counted in the Results box -- which is what happens for db until the kit has a route
// that makes one.
//
// USE CONFIGURATION, as in 2htm and extCheck: when it is marked at OK, every field
// is saved in %LOCALAPPDATA%\BatCon\configs\BatCon.inix and loaded the next time;
// when it is not, the file is removed and BatCon starts from its defaults. Default
// settings restores the defaults and removes the file. This replaces the template's
// "saved the moment it is answered", which the launchpad pattern does not follow.
//
// FILE SAFETY: each result is written to a temporary file and moved into place only
// when its conversion succeeds; an existing result is kept unless Force replacements
// is checked; a source is never overwritten; two sources with one name get name_2.
//
// Copyright 2026 by Jamal Mazrui. MIT License.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Homer;

namespace BatCon
{
public static class Program
{
    private const string sAppName = "BatCon";
    private const string sGitHubOwner = "JamalMazrui";
    private const string sSettingsFile = "BatCon.inix";
    private const string sSection = "Settings";

    private static bool bForce = false;
    private static bool bUseConfig = false;
    private static bool bViewOutput = false;
    private static string sOutput = "";
    private static string sSource = "";
    private static string sTarget = "md";

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int iProcessId);

    [STAThread]
    public static int Main(string[] aArguments)
    {
        Log.start(sAppName);
        Paths.start(sAppName);
        Elevate.configure(sGitHubOwner, sAppName, BuildVersion.Version);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (aArguments != null && aArguments.Length > 0)
        {
            // Print to the console it was started from, unless the output is already
            // going somewhere, as when a script or the kit's check reads it.
            if (!Console.IsOutputRedirected) AttachConsole(-1);
            return runFromCommandLine(aArguments);
        }
        loadConfiguration();
        return runFromDialog();
    }

    // ---- settings: Use configuration --------------------------------------

    private static string settingsPath() { return Paths.configFile(sSettingsFile); }

    private static string defaultSource()
    {
        try { return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments); }
        catch (Exception) { return ""; }
    }

    private static bool restoreDefaults()
    {
        sSource = defaultSource();
        sOutput = Batch.deriveOutput(sSource);
        sTarget = "md";
        bForce = false; bViewOutput = false; bUseConfig = false;
        return true;
    }

    // loadConfiguration: the saved fields when Use configuration was marked last time,
    // otherwise the defaults.
    private static bool loadConfiguration()
    {
        restoreDefaults();
        string sPath = settingsPath();
        if (!File.Exists(sPath) || InixCodec.readValue(sPath, sSection, "UseConfig", "0") != "1") return true;
        sSource = InixCodec.readValue(sPath, sSection, "Source", sSource);
        sOutput = InixCodec.readValue(sPath, sSection, "Output", sOutput);
        sTarget = InixCodec.readValue(sPath, sSection, "Target", sTarget);
        bForce = InixCodec.readValue(sPath, sSection, "Force", "0") == "1";
        bViewOutput = InixCodec.readValue(sPath, sSection, "ViewOutput", "0") == "1";
        bUseConfig = true;
        Log.info("Configuration loaded from " + sPath);
        return true;
    }

    // saveConfiguration: at OK, every field when Use configuration is marked; otherwise
    // the file is removed, so the next start is from the defaults.
    private static bool saveConfiguration()
    {
        string sPath = settingsPath();
        try
        {
            if (!bUseConfig) { if (File.Exists(sPath)) { File.Delete(sPath); Log.info("Configuration removed: " + sPath); } return true; }
            InixCodec.writeValue(sPath, sSection, "UseConfig", "1");
            InixCodec.writeValue(sPath, sSection, "Source", sSource);
            InixCodec.writeValue(sPath, sSection, "Output", sOutput);
            InixCodec.writeValue(sPath, sSection, "Target", sTarget);
            InixCodec.writeValue(sPath, sSection, "Force", bForce ? "1" : "0");
            InixCodec.writeValue(sPath, sSection, "ViewOutput", bViewOutput ? "1" : "0");
            Log.info("Configuration saved in " + sPath);
        }
        catch (Exception oError) { Log.error("Configuration: " + oError.Message); }
        return true;
    }

    // ---- the dialog ---------------------------------------------------------

    // THE TARGET FORMATS OFFERED ARE ONLY THE VALID ONES (15 November 2026). The author's ruling of 12 November, "only
    // offer valid conversions", put Conversion.targetsForPaths in the kit (1.220.0): what every one of the sources can
    // become. BatCon still listed a fixed twelve through allTargets, so its check failed and push stopped. The list now
    // comes from the files the source names, sorted by label, so a letter reaches its format, and it changes when the
    // source does. A source with no file that converts, or files with no format in common, gives the one line
    // sNoTarget, which says what to do.
    private const string sNoTarget = "No format: name sources that convert, such as *.docx";

    // targetsFor: the extensions every file in the source can become, with their labels, sorted by label.
    private static string[] targetsFor(string sSourceText, out string[] aLabels)
    {
        List<string> lsProblems = new List<string>();
        List<string> lsFiles = Batch.discover(Batch.tokens(sSourceText ?? ""), lsProblems);
        string[] aKitLabels;
        string[] aKitTargets = Conversion.targetsForPaths(lsFiles.ToArray(), out aKitLabels);
        List<string[]> lsPairs = new List<string[]>();
        for (int i = 0; i < aKitTargets.Length; i++) lsPairs.Add(new string[] { aKitLabels[i], aKitTargets[i] });
        lsPairs.Sort(delegate(string[] a, string[] b) { return string.Compare(a[0], b[0], StringComparison.OrdinalIgnoreCase); });
        aLabels = new string[lsPairs.Count];
        string[] aTypes = new string[lsPairs.Count];
        for (int i = 0; i < lsPairs.Count; i++) { aLabels[i] = lsPairs[i][0]; aTypes[i] = lsPairs[i][1]; }
        Log.info("Target formats for [" + sSourceText + "]: " + Batch.count(lsFiles.Count, "file") + ", " + Batch.count(aTypes.Length, "format")
            + (aTypes.Length > 0 ? " (" + string.Join(", ", aTypes) + ")" : "") + (lsProblems.Count > 0 ? "; " + string.Join("; ", lsProblems.ToArray()) : ""));
        return aTypes;
    }

    // fillTargets: the Target format list for the current source, keeping the chosen format when it is still offered.
    private static bool fillTargets(ListBox lbTarget, string[] aLabels, string[] aTargets, string sKeep)
    {
        lbTarget.BeginUpdate();
        lbTarget.Items.Clear();
        if (aLabels.Length == 0) lbTarget.Items.Add(sNoTarget);
        else foreach (string sLabel in aLabels) lbTarget.Items.Add(sLabel);
        int iKeep = Array.IndexOf(aTargets, sKeep);
        lbTarget.SelectedIndex = iKeep >= 0 ? iKeep : 0;
        lbTarget.EndUpdate();
        return true;
    }

    // firstSourceFile: the first file the source names -- a file, or the first file in a folder -- for describing what
    // a target format makes from it; "" when there is none yet.
    private static string firstSourceFile(string sSourceText)
    {
        try
        {
            foreach (string sRaw in (sSourceText ?? "").Split(new char[] { ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string sOne = sRaw.Trim().Trim('"');
                if (sOne.Length == 0) continue;
                if (System.IO.File.Exists(sOne)) return sOne;
                if (System.IO.Directory.Exists(sOne))
                    foreach (string sFile in System.IO.Directory.GetFiles(sOne)) return sFile;
            }
        }
        catch (Exception) { }
        return "";
    }

    private static int runFromDialog()
    {
        string[] aLabels, aTargets;
        while (true)
        {
            string sButton;
            using (LaunchDialog oLaunch = new LaunchDialog(sAppName))
            {
                oLaunch.sourcePick = "folder";
                TextBox tbSource = oLaunch.addSourceBand(sSource,
                    "One or more files, folders or wildcard patterns such as *.pdf, separated by semicolons or new lines, typed as they are, no quotes needed. A folder means every file in it.",
                    "");

                // BatCon's own choice: what to convert to.
                oLaunch.dialog.addBand();
                aTargets = targetsFor(sSource, out aLabels);
                int iTarget = Array.IndexOf(aTargets, sTarget);
                List<string> lsShown = new List<string>(aLabels.Length > 0 ? aLabels : new string[] { sNoTarget });
                ListBox lbTarget = oLaunch.dialog.addPickBox("&Target format:", lsShown, iTarget >= 0 ? aLabels[iTarget] : lsShown[0],
                    "The formats every file in the source can become. It changes when the source does.");
                // SHIFT+F1 ON A FORMAT (10 December 2026): what it makes and the tools the kit tries in order, for the
                // first file of the source as it stands when the key is pressed.
                Homer.LbcHints.setItemDescriber(lbTarget, delegate(string sItem) {
                    return Homer.Conversion.targetHint(firstSourceFile(tbSource.Text), sItem);
                });
                oLaunch.dialog.endBand();

                TextBox tbOutput = oLaunch.addOutputBand(sOutput,
                    "Where each converted file is written. Blank means beside its source.",
                    "");

                // THE OUTPUT FOLLOWS THE SOURCE while it still mirrors it, whether the source is
                // browsed or typed; a folder the user chose, or typed, stays put.
                string sMirror = Batch.deriveOutput(tbSource.Text);
                Action followSource = delegate()
                {
                    bool bMirrors = tbOutput.Text.Trim() == "" || string.Equals(tbOutput.Text.Trim(), sMirror, StringComparison.OrdinalIgnoreCase);
                    sMirror = Batch.deriveOutput(tbSource.Text);
                    if (bMirrors) tbOutput.Text = sMirror;
                    // The formats follow the source too, keeping the one chosen when it is still offered.
                    int iShown = lbTarget.SelectedIndex;
                    string sKeep = (iShown >= 0 && iShown < aTargets.Length) ? aTargets[iShown] : sTarget;
                    aTargets = targetsFor(tbSource.Text, out aLabels);
                    fillTargets(lbTarget, aLabels, aTargets, sKeep);
                };
                oLaunch.sourceChosen = followSource;
                tbSource.Leave += delegate(object oSender, EventArgs evArgs) { followSource(); };

                // THE KIT'S SENTENCES (15 November 2026, the keyboard audit's BC01): Browse local source, Choose output
                // directory, Use configuration and View output directory say the same in every launch app, so each takes
                // the kit's tip, passed as "". Where the settings file lives is in help\BatCon.md.
                oLaunch.addOperationBands(bForce, "",
                    bUseConfig, "",
                    bViewOutput, "");

                sButton = oLaunch.run();

                // Harvest every field before the dialog is disposed, so a return keeps what was typed.
                sSource = (tbSource.Text ?? "").Trim();
                sOutput = (tbOutput.Text ?? "").Trim();
                int iPicked = lbTarget.SelectedIndex;
                if (iPicked >= 0 && iPicked < aTargets.Length) sTarget = aTargets[iPicked];
                bForce = oLaunch.forceBox.Checked;
                bViewOutput = oLaunch.viewOutputBox.Checked;
                bUseConfig = oLaunch.useConfigBox.Checked;
            }
            if (sButton == "Cancel") return 0;
            if (sButton == "Default settings")
            {
                restoreDefaults();
                try { if (File.Exists(settingsPath())) File.Delete(settingsPath()); } catch (Exception) { }
                Log.info("Default settings restored");
                continue;
            }
            if (aTargets.Length == 0)
            {
                LbcMessage.show("The source names no files with a format in common to convert to. Name files of one kind, such as *.docx, or a folder of them.",
                    sAppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                continue;
            }
            if (!confirmOutput(sOutput)) continue;
            saveConfiguration();
            break;
        }
        List<string> lsProblems = new List<string>();
        List<string> lsFiles = Batch.discover(Batch.tokens(sSource), lsProblems);
        List<string> lsReport = new List<string>();
        string sOpen;
        int iResult = runJob(lsFiles, lsProblems, lsReport, true, out sOpen);
        LaunchDialog.finish(sAppName, string.Join("\r\n", lsReport.ToArray()), iResult != 0, bViewOutput ? sOpen : "");
        return iResult;
    }

    // confirmOutput: offer to make an output directory that does not exist yet, Yes by default -- the kit's
    // question, the same in every launch app (kit 1.258.0, 18 November 2026).
    private static bool confirmOutput(string sFolder)
    {
        return LaunchDialog.confirmOutput(sAppName, sFolder);
    }

    // ---- the command line ---------------------------------------------------

    private static int runFromCommandLine(string[] aArguments)
    {
        List<string> lsSources = new List<string>();
        bool bList = false;
        // KEYLINE'S WORDS (13 December 2026). Jamal's KeyLine toolkit named each conversion by its two types with 2 for
        // "to": pdf2htm converted *.pdf in the current folder, and 2htm converted every file there. BatCon takes the same
        // word in place of -t, so batcon pdf2htm, or batcon 2htm chapter*.*, works as KeyLine did, and batcon /commands
        // makes a pdf2htm command, and the rest, that runs it. sWordSource is the type the word names before the 2, ""
        // for every type; bWord says a word was given.
        string sWordSource = "", sWordTarget = "";
        bool bWord = false;
        // USE CONFIGURATION FIRST, wherever it is written, so the switches after it can
        // still change any setting it loads.
        foreach (string sArgument in aArguments)
        {
            string sSwitch = Util.switchName(sArgument);
            if (sSwitch == "use-configuration" || sSwitch == "u") { loadConfiguration(); break; }
        }
        for (int i = 0; i < aArguments.Length; i++)
        {
            string sArgument = aArguments[i];
            string sSwitch = Util.switchName(sArgument);
            string sNext = (i + 1 < aArguments.Length) ? aArguments[i + 1] : "";
            if (sSwitch == "help" || sSwitch == "h" || sArgument == "/?") { Console.WriteLine(helpText()); return 0; }
            else if (sSwitch == "source" || sSwitch == "source-paths" || sSwitch == "s") { lsSources.Add(sNext); i++; }
            else if (sSwitch == "to" || sSwitch == "target-format" || sSwitch == "t") { sTarget = Conversion.typeOf(sNext); i++; }
            else if (sSwitch == "output-directory" || sSwitch == "output" || sSwitch == "o") { sOutput = sNext; i++; }
            else if (sSwitch == "force-replacements" || sSwitch == "force" || sSwitch == "f") bForce = true;
            else if (sSwitch == "view-output-directory" || sSwitch == "view-output" || sSwitch == "view" || sSwitch == "v") bViewOutput = true;
            else if (sSwitch == "use-configuration" || sSwitch == "u") { }
            else if (sSwitch == "list") bList = true;
            else if (sSwitch == "commands") return writeCommands();
            else if (sSwitch == "default-settings" || sSwitch == "defaults" || sSwitch == "d")
            {
                try { if (File.Exists(settingsPath())) File.Delete(settingsPath()); } catch (Exception) { }
                Console.WriteLine("Default settings restored.");
                return 0;
            }
            else if (sSwitch != "")
            {
                Console.WriteLine("Unknown switch " + sArgument + ". Run with /help to see the switches.");
                Log.error("Unknown switch: " + sArgument);
                return 1;
            }
            else if (!bWord && isConversionWord(sArgument, out sWordSource, out sWordTarget))
            {
                bWord = true;
                sTarget = sWordTarget;
                Log.info("Conversion word " + sArgument + ": " + (sWordSource == "" ? "every type" : sWordSource) + " to " + sTarget);
            }
            else lsSources.Add(sArgument);
        }
        // AS KEYLINE DID, A WORD ALONE WORKS ON THE CURRENT FOLDER: *.pdf for pdf2htm, every file for 2htm.
        if (bWord && lsSources.Count == 0)
            lsSources.Add(Path.Combine(Directory.GetCurrentDirectory(), sWordSource == "" ? "*.*" : "*." + sWordSource));
        if (bList)
        {
            // The formats the named sources can become. A command says everything it needs, so with no source named it
            // says how to name one, rather than reading the dialog's saved settings.
            if (lsSources.Count == 0)
            {
                Console.WriteLine("Name the files to list formats for, such as: batcon \"C:\\Reports\\*.pdf\" /list");
                return 1;
            }
            string sListed = Sources.join(lsSources);
            string[] aLabels;
            targetsFor(sListed, out aLabels);
            if (aLabels.Length == 0) { Console.WriteLine(sNoTarget); return 1; }
            foreach (string sLabel in aLabels) Console.WriteLine(sLabel);
            return 0;
        }
        List<string> lsProblems = new List<string>();
        List<string> lsFiles = Batch.discover(lsSources, lsProblems);
        List<string> lsReport = new List<string>();
        string sOpen;
        int iResult = runJob(lsFiles, lsProblems, lsReport, false, out sOpen);
        foreach (string sLine in lsReport) Console.WriteLine(sLine);
        if (bViewOutput && sOpen != "")
        {
            try { if (Directory.Exists(sOpen)) Process.Start("explorer.exe", "\"" + sOpen + "\""); } catch (Exception oError) { Log.error("View output directory: " + oError.Message); }
        }
        return iResult;
    }

    // ---- the batch ----------------------------------------------------------

    // runJob: skip, by type, every source that does not convert to the target, saying why;
    // convert the rest; report each outcome with its count.
    // sOpen gives back the folder View output directory would open.
    //
    // bShow: from the dialog, the work runs under the kit's LaunchProgress window
    // (23 October 2026): "BatCon, <status>" in its title, a status box, Cancel
    // (Escape), and speech only while BatCon is the window in front, so a batch
    // never talks over work in another program. From the command line nothing is
    // shown or spoken, and the report goes to the console.
    private static int runJob(List<string> lsFiles, List<string> lsProblems, List<string> lsReport, bool bShow, out string sOpen)
    {
        sOpen = "";
        LaunchProgress oProgress = bShow ? new LaunchProgress(sAppName, "Finding the files", delegate(string sLine) { Log.info(sLine); }) : null;
        try { return runJobShown(lsFiles, lsProblems, lsReport, oProgress, out sOpen); }
        finally { if (oProgress != null) oProgress.Dispose(); }
    }

    private static int runJobShown(List<string> lsFiles, List<string> lsProblems, List<string> lsReport, LaunchProgress oProgress, out string sOpen)
    {
        sOpen = "";
        foreach (string sProblem in lsProblems) Log.error(sProblem);
        if (lsFiles.Count == 0 || sTarget == "")
        {
            lsReport.Add("Nothing to do: no source file was found" + (sTarget == "" ? ", and no target format was chosen." : "."));
            lsReport.AddRange(lsProblems);
            return 1;
        }
        // SKIPPING, BY TYPE: one message per source type that has no conversion to the target.
        Dictionary<string, List<string>> dSkipped = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        List<string> lsToConvert = new List<string>();
        foreach (string sFile in lsFiles)
        {
            string sType = Conversion.typeOf(sFile);
            if (sType != "" && Conversion.canConvert(sFile, "x." + sTarget)) { lsToConvert.Add(sFile); continue; }
            string sKey = sType == "" ? "(no extension)" : sType;
            if (!dSkipped.ContainsKey(sKey)) dSkipped[sKey] = new List<string>();
            dSkipped[sKey].Add(sFile);
        }
        List<string> lsSkipLines = new List<string>();
        int iSkippedNoRoute = 0;
        List<string> lsTypes = new List<string>(dSkipped.Keys);
        lsTypes.Sort(StringComparer.OrdinalIgnoreCase);
        foreach (string sType in lsTypes)
        {
            iSkippedNoRoute += dSkipped[sType].Count;
            string sLine = "Skipping " + Batch.count(dSkipped[sType].Count, "file") + " of type " + sType
                + ": the Homer kit has no conversion from " + sType + " to " + sTarget + ".";
            lsSkipLines.Add(sLine);
            Log.info(sLine);
            if (oProgress != null) oProgress.status(sLine);
        }

        string sOutputFull = sOutput == "" ? "" : Path.GetFullPath(Environment.ExpandEnvironmentVariables(sOutput.Trim('"')));
        Log.info("Batch: " + lsToConvert.Count + " files to " + sTarget + (sOutputFull == "" ? ", each beside its source" : " in " + sOutputFull)
            + (bForce ? ", replacing results" : ""));
        if (oProgress != null && lsToConvert.Count > 0) oProgress.status("Converting " + Batch.count(lsToConvert.Count, "file") + " to " + sTarget);
        HashSet<string> hsReserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> hsSources = new HashSet<string>(lsFiles, StringComparer.OrdinalIgnoreCase);
        int iConverted = 0, iFailed = 0, iKept = 0, iAt = 0;
        // INCOMPLETE IS NOT SUCCESS (30 October 2026, from an audit by another AI): the exit code
        // looked only at failed conversions, so a path that could not be found, or a run stopped
        // with Cancel, ended with 0. Problems found before converting, and Cancel, now end with 3,
        // as a failure does; a type skipped for want of a conversion is still not a failure.
        int iProblemsBefore = lsProblems.Count;
        bool bCancelled = false;
        List<string> lsLines = new List<string>();
        foreach (string sFile in lsToConvert)
        {
            // Cancel in the progress window stops before the next file.
            if (oProgress != null && oProgress.cancelled)
            {
                lsProblems.Add("Cancelled: " + Batch.count(lsToConvert.Count - iAt, "file") + " not converted.");
                bCancelled = true;
                break;
            }
            iAt++;
            if (oProgress != null) oProgress.step(Path.GetFileName(sFile), iAt - 1, lsToConvert.Count);
            string sFolder = sOutputFull == "" ? Path.GetDirectoryName(sFile) : sOutputFull;
            string sResultPath = Batch.destination(sFile, sFolder, sTarget, hsReserved, hsSources);
            string sOutcome = Batch.convertOne(sFile, sResultPath, bForce);
            if (sOutcome.StartsWith("Converted")) iConverted++;
            else if (sOutcome.StartsWith("Skipped")) iKept++;
            else iFailed++;
            lsLines.Add(sOutcome);
        }
        lsReport.Add(Batch.count(iConverted, "file") + " converted, " + iKept + " kept as they were, "
            + iSkippedNoRoute + " skipped for want of a conversion, " + iFailed + " failed.");
        if (iKept > 0) lsReport.Add(LaunchDialog.keptLine(iKept, "file"));
        lsReport.AddRange(lsSkipLines);
        lsReport.AddRange(lsProblems);
        lsReport.AddRange(lsLines);
        lsReport.Add("The log: " + Log.path);
        Log.info(lsReport[0]);
        sOpen = sOutputFull != "" ? sOutputFull : (lsFiles.Count > 0 ? Path.GetDirectoryName(lsFiles[0]) : "");
        return (iFailed > 0 || bCancelled || iProblemsBefore > 0) ? 3 : 0;
    }

    // isConversionWord: true for a KeyLine-style word such as pdf2htm or 2htm, whose target is a type the kit makes, and
    // which is not the name of a file or folder here. sFrom is the type before the 2, "" for every type; sTo the type after.
    private static bool isConversionWord(string sArgument, out string sFrom, out string sTo)
    {
        sFrom = "";
        sTo = "";
        if (String.IsNullOrEmpty(sArgument) || File.Exists(sArgument) || Directory.Exists(sArgument)) return false;
        System.Text.RegularExpressions.Match oMatch = System.Text.RegularExpressions.Regex.Match(sArgument.ToLowerInvariant(), @"^([a-z0-9]*?)2([a-z0-9]+)$");
        if (!oMatch.Success) return false;
        sTo = Conversion.typeOf(oMatch.Groups[2].Value);
        bool bKnown = false;
        foreach (string sRoute in Conversion.routeNames()) if (sRoute.EndsWith("2" + sTo, StringComparison.OrdinalIgnoreCase)) { bKnown = true; break; }
        if (!bKnown) { sTo = ""; return false; }
        sFrom = Conversion.typeOf(oMatch.Groups[1].Value);
        return true;
    }

    // writeCommands: /commands, KeyLine's commands again (13 December 2026). One small .cmd file for every conversion
    // the kit's table names (pdf2htm.cmd, docx2md.cmd, ...) and one for every target alone (2htm.cmd, 2docx.cmd, ...),
    // each running this BatCon with its own name and whatever follows it, in %LOCALAPPDATA%\BatCon\commands, which is
    // put on your own PATH. A new command prompt then takes pdf2htm, or 2htm chapter*.*, as KeyLine did. Running it
    // again rewrites them, so a new BatCon's new conversions are added. A pair the table does not name, such as
    // pdf2xlsx, still works as batcon pdf2xlsx.
    private static int writeCommands()
    {
        string sFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), sAppName, "commands");
        string sExe = Application.ExecutablePath;
        int iWritten = 0;
        try
        {
            Directory.CreateDirectory(sFolder);
            List<string> lsWords = new List<string>();
            HashSet<string> hsTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string sRoute in Conversion.routeNames())
            {
                string sFrom, sTo;
                if (!isConversionWord(sRoute, out sFrom, out sTo)) continue;
                if (!Conversion.isOfferedTarget(sTo)) continue;
                lsWords.Add(sRoute.ToLowerInvariant());
                hsTargets.Add(sTo);
            }
            foreach (string sTo in hsTargets) lsWords.Add("2" + sTo);
            foreach (string sWord in lsWords)
            {
                string sText = "@echo off\r\nrem " + sWord + ".cmd -- made by batcon /commands: " + sWord + " as KeyLine had it, run by BatCon.\r\n"
                    + "\"" + sExe + "\" " + sWord + " %*\r\n";
                File.WriteAllText(Path.Combine(sFolder, sWord + ".cmd"), sText, new UTF8Encoding(false));
                iWritten++;
            }
            Log.info("commands: " + iWritten + " written to " + sFolder);
            string sPath = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User) ?? "";
            bool bOnPath = false;
            foreach (string sPart in sPath.Split(';')) if (String.Equals(sPart.Trim().TrimEnd('\\'), sFolder, StringComparison.OrdinalIgnoreCase)) bOnPath = true;
            if (!bOnPath)
            {
                Environment.SetEnvironmentVariable("Path", sPath.TrimEnd(';') + (sPath.Trim().Length > 0 ? ";" : "") + sFolder, EnvironmentVariableTarget.User);
                Log.info("commands: " + sFolder + " added to the user's Path");
            }
            Console.WriteLine(iWritten + (iWritten == 1 ? " command" : " commands") + " written to " + sFolder + (bOnPath ? "." : ", which is now on your Path."));
            Console.WriteLine("Open a new command prompt and type one, such as pdf2htm, or 2htm chapter*.*");
            return 0;
        }
        catch (Exception oError)
        {
            Log.exception(oError);
            Console.WriteLine("The commands could not all be written: " + oError.Message);
            return 3;
        }
    }

    private static string helpText()
    {
        StringBuilder sbText = new StringBuilder();
        sbText.AppendLine("BatCon " + BuildVersion.Version + " -- convert many files at once between formats.");
        sbText.AppendLine("");
        sbText.AppendLine("  batcon                          the dialog");
        sbText.AppendLine("  batcon <paths> -t <format> [-o <folder>] [-f] [-u] [-v]");
        sbText.AppendLine("  batcon files /list              the formats every one of the files can become");
        sbText.AppendLine("  batcon pdf2htm [<paths>]        KeyLine's words: *.pdf here, or the paths named, to htm");
        sbText.AppendLine("  batcon 2htm [<paths>]           every file here, or the paths named, to htm");
        sbText.AppendLine("  batcon /commands                makes pdf2htm, 2htm and the rest as commands on your Path");
        sbText.AppendLine("  batcon -d                       settings back to their defaults");
        sbText.AppendLine("  batcon -h");
        sbText.AppendLine("");
        sbText.AppendLine("  <paths>                         files, folders or patterns such as *.pdf");
        sbText.AppendLine("  -s, --source-paths <path>       one more source, as often as wanted (/source too)");
        sbText.AppendLine("  -t, --target-format <format>    the format to convert to, such as md or docx");
        sbText.AppendLine("  -o, --output-directory <folder> where results go; without it, beside each source");
        // THE KIT'S WORDS FOR THE STANDARD SWITCHES (18 November 2026), the same in every launch app.
        sbText.AppendLine("  -f, --force-replacements        " + LaunchDialog.forceSwitch);
        sbText.AppendLine("  -u, --use-configuration         " + LaunchDialog.useConfigSwitch);
        sbText.AppendLine("  -v, --view-output-directory     " + LaunchDialog.viewOutputSwitch);
        sbText.AppendLine("  -d, --default-settings          " + LaunchDialog.defaultSettingsSwitch);
        sbText.AppendLine("  -h, --help                      " + LaunchDialog.helpSwitch);
        sbText.AppendLine("");
        sbText.AppendLine("A source that does not convert to the format is skipped and counted. Switches may be");
        sbText.AppendLine("written /switch, -switch or --switch, in any case. Exit code: 0 done, 1 nothing to do or");
        sbText.AppendLine("an unknown switch, 3 some files failed. Logging is automatic: each run writes");
        sbText.AppendLine("%LOCALAPPDATA%\\BatCon\\logs\\BatCon-yyyyMMdd-HHmmss.log.");
        return sbText.ToString();
    }
}
}
