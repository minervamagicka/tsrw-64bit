using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using Package;
using Package.Sims3Files;
using Package.Sims3Files.InternalRCOL;
using Sims3WorkshopSDK;
using Sims3WorkshopSDK.Interfaces;

namespace TSRWCASExtensions
{
    public class CASExtensionsPlugin : WorkshopExtension, IToolPlugin
    {
        private const string QuickButtonName = "mmCasExtSlotButton";
        private const string SlotTreeRootName = "mmCasExtSlotRoot";

        private Timer _uiTimer;
        private bool _mainFormLodHooked;
        private readonly Dictionary<IntPtr, bool> _hookedWizardForms = new Dictionary<IntPtr, bool>();

        public override string Name
        {
            get { return "CASExtensions Slot & Cloning Addon"; }
        }

        public override int SortOrder
        {
            get { return 10; }
        }

        public string MenuItemText
        {
            get { return "CASExtension Slots & Bone Helper (NoseRing / Mascara / Scalp / Face / Pets)..."; }
        }

        public bool RequiresProject
        {
            get { return true; }
        }

        public override PluginResult Initialize()
        {
            _uiTimer = new Timer();
            _uiTimer.Interval = 350;
            _uiTimer.Tick += OnUiTick;
            _uiTimer.Start();
            return PluginResult.OK;
        }

        public override PluginResult Close()
        {
            if (_uiTimer != null)
            {
                _uiTimer.Stop();
                _uiTimer.Dispose();
                _uiTimer = null;
            }
            return PluginResult.OK;
        }

        public void Open()
        {
            OpenSlotHelperDialog();
        }

        private void OnUiTick(object sender, EventArgs e)
        {
            try
            {
                EnsureMainFormLodHook();
                TryInjectProjectTabButton();
                TryHookNewProjectForms();
            }
            catch
            {
            }
        }

        private void EnsureMainFormLodHook()
        {
            if (_mainFormLodHooked || Workshop == null) return;
            Form mainForm = Workshop.GetParentForm();
            if (mainForm == null || mainForm.IsDisposed) return;

            _mainFormLodHooked = true;
            mainForm.TextChanged += delegate
            {
                try
                {
                    PreSyncMainFormLodForIncomingProject(mainForm);
                }
                catch
                {
                }
            };
        }

        private void PreSyncMainFormLodForIncomingProject(Form mainForm)
        {
            if (Workshop == null || mainForm == null) return;
            if (Workshop.GetCurrentProjectModel() != null) return;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo[] fields = mainForm.GetType().GetFields(flags);

            IWorkshopProject incomingProj = null;
            FieldInfo lodField = null;
            for (int i = 0; i < fields.Length; i++)
            {
                Type ft = fields[i].FieldType;
                if (incomingProj == null && typeof(IWorkshopProject).IsAssignableFrom(ft))
                {
                    incomingProj = fields[i].GetValue(mainForm) as IWorkshopProject;
                }
                else if (lodField == null && ft == typeof(Lod))
                {
                    lodField = fields[i];
                }
            }

            if (incomingProj == null || lodField == null) return;
            DBPF pkg = incomingProj.CurrentPackage as DBPF;
            if (pkg == null) return;

            List<ResKey> vpxyKeys = pkg.SearchEntries(new ResKey(DBPFType.VPXY));
            if (vpxyKeys == null || vpxyKeys.Count == 0) return;

            bool has0 = false, has1 = false, has2 = false, has3 = false;
            for (int k = 0; k < vpxyKeys.Count; k++)
            {
                VisualProxy vp = pkg.GetEntry(vpxyKeys[k]) as VisualProxy;
                if (vp == null || vp.Entries == null) continue;
                for (int e = 0; e < vp.Entries.Count; e++)
                {
                    VPXY ve = vp.Entries[e] as VPXY;
                    if (ve == null || ve.entries == null) continue;
                    for (int m = 0; m < ve.entries.Count; m++)
                    {
                        VPXY.VPXEntryEntry ee = ve.entries[m];
                        if (ee == null || ee.type != 0) continue;
                        if (ee.msIndex == 0) has0 = true;
                        else if (ee.msIndex == 1) has1 = true;
                        else if (ee.msIndex == 2) has2 = true;
                        else has3 = true;
                    }
                }
            }

            Lod targetLod = has0 ? Lod.UltraHigh : (has1 ? Lod.High : (has2 ? Lod.Medium : (has3 ? Lod.Low : Lod.High)));
            Lod curLod = (Lod)lodField.GetValue(mainForm);
            if (curLod == targetLod) return;

            lodField.SetValue(mainForm, targetLod);

            CheckBox vh = FindControlByName(mainForm, "veryHighLod") as CheckBox;
            CheckBox hi = FindControlByName(mainForm, "highLod") as CheckBox;
            CheckBox md = FindControlByName(mainForm, "mediumLod") as CheckBox;
            CheckBox lo = FindControlByName(mainForm, "lowLod") as CheckBox;
            if (vh != null) vh.Checked = targetLod == Lod.UltraHigh;
            if (hi != null) hi.Checked = targetLod == Lod.High;
            if (md != null) md.Checked = targetLod == Lod.Medium;
            if (lo != null) lo.Checked = targetLod == Lod.Low;
        }

        private void TryInjectProjectTabButton()
        {
            if (Workshop == null) return;
            Form mainForm = Workshop.GetParentForm();
            if (mainForm == null || mainForm.IsDisposed) return;

            Control fitTrack = FindControlByName(mainForm, "FitTrackbar");
            if (fitTrack == null || fitTrack.Parent == null) return;

            Control panel = fitTrack.Parent;
            if (panel.Controls.ContainsKey(QuickButtonName)) return;

            int leftX = fitTrack.Right + 36;
            Control existingAddBtn = panel.Controls["mmAddMeshGroupButton"];
            if (existingAddBtn != null)
            {
                leftX = existingAddBtn.Right + 6;
            }

            Button btn = new Button();
            btn.Name = QuickButtonName;
            btn.Text = "CAS Slot (Ext)";
            btn.Size = new Size(98, 23);
            btn.Location = new Point(leftX, Math.Max(2, fitTrack.Top));
            btn.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            btn.UseVisualStyleBackColor = true;
            btn.Click += delegate { OpenSlotHelperDialog(); };
            panel.Controls.Add(btn);
            btn.BringToFront();
        }

        private void TryHookNewProjectForms()
        {
            for (int i = 0; i < Application.OpenForms.Count; i++)
            {
                Form f = Application.OpenForms[i];
                if (f == null || f.IsDisposed || !f.IsHandleCreated) continue;

                if (FindStaticCaspListField(f.GetType()) == null) continue;

                EnsureExtendedWizardSetup(f);
            }
        }

        public static FieldInfo FindStaticCaspListField(Type formType)
        {
            if (formType == null) return null;
            FieldInfo[] fields = formType.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            for (int i = 0; i < fields.Length; i++)
            {
                if (fields[i].FieldType == typeof(List<CASP>))
                {
                    return fields[i];
                }
            }
            return null;
        }

        public static MethodInfo FindTreeViewAfterSelectMethod(Type formType)
        {
            if (formType == null) return null;
            MethodInfo[] methods = formType.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            for (int i = 0; i < methods.Length; i++)
            {
                ParameterInfo[] ps = methods[i].GetParameters();
                if (methods[i].ReturnType == typeof(void) &&
                    ps.Length == 2 &&
                    ps[0].ParameterType == typeof(object) &&
                    ps[1].ParameterType == typeof(TreeViewEventArgs))
                {
                    return methods[i];
                }
            }
            return null;
        }

        private void EnsureExtendedWizardSetup(Form wizForm)
        {
            Type formType = wizForm.GetType();

            FieldInfo listField = FindStaticCaspListField(formType);
            if (listField != null)
            {
                List<CASP> caspList = listField.GetValue(null) as List<CASP>;
                if (caspList != null && caspList.Count > 0)
                {
                    bool alreadyInjected = false;
                    for (int i = 0; i < Math.Min(60, caspList.Count); i++)
                    {
                        if (caspList[i] != null && caspList[i].str1 != null &&
                            caspList[i].str1.StartsWith("ext_", StringComparison.OrdinalIgnoreCase))
                        {
                            alreadyInjected = true;
                            break;
                        }
                    }

                    if (!alreadyInjected)
                    {
                        InjectAllExtendedTemplates(caspList);
                    }
                }
            }

            TreeView tv = (FindControlByName(wizForm, "treeView1") as TreeView) ?? (FindFirstControlOfType(wizForm, typeof(TreeView)) as TreeView);
            if (tv == null || !tv.Enabled || tv.Nodes.Count == 0) return;

            bool isAccessoryPage = false;
            bool isMakeupPage = false;
            for (int i = 0; i < tv.Nodes.Count; i++)
            {
                if (tv.Nodes[i].Name == SlotTreeRootName) return;
                string nt = tv.Nodes[i].Text ?? "";
                if (nt.Equals("Game Accessory", StringComparison.OrdinalIgnoreCase)) isAccessoryPage = true;
                else if (nt.Equals("Game Makeup/Overlay", StringComparison.OrdinalIgnoreCase)) isMakeupPage = true;
            }
            if (!isAccessoryPage && !isMakeupPage)
            {
                return;
            }

            tv.TreeViewNodeSorter = null;

            if (isAccessoryPage)
            {
                TreeNode root = new TreeNode("★ SDM's CASExtensions Slots");
                root.Name = SlotTreeRootName;
                root.Tag = new WizardSlotFilter(null, 0x10u, 0u, 0);

                TreeNode extHuman = new TreeNode("★ Human Slots");
                extHuman.Tag = new WizardSlotFilter(new uint[] { 0x0Au, 0x0Fu }, 0x10u, 0x100u, 0);
                AddFilterNode(extHuman, "★ Nose Ring (0x0A)", new uint[] { 0x0Au }, 0x10u, 0x100u, 0);
                AddFilterNode(extHuman, "★ Engagement Ring (0x0F)", new uint[] { 0x0Fu }, 0x10u, 0x100u, 0);
                root.Nodes.Add(extHuman);

                TreeNode extPets = new TreeNode("★ Pet Slots");
                extPets.Tag = new WizardSlotFilter(new uint[] { 0x39u, 0x3Au, 0x2Fu }, 0u, 0u, 0);

                TreeNode petDog = new TreeNode("★ Large Dog Slots");
                petDog.Tag = new WizardSlotFilter(new uint[] { 0x39u, 0x3Au, 0x2Fu }, 0u, 0x400u, 0);
                AddFilterNode(petDog, "★ Large Dog Blanket (0x39)", new uint[] { 0x39u }, 0u, 0x400u, 0);
                AddFilterNode(petDog, "★ Large Dog BreastCollar (0x3A)", new uint[] { 0x3Au }, 0u, 0x400u, 0);
                AddFilterNode(petDog, "★ Large Dog PetBody Mesh (0x2F)", new uint[] { 0x2Fu }, 0u, 0x400u, 0);
                extPets.Nodes.Add(petDog);

                TreeNode petLittleDog = new TreeNode("★ Little Dog Slots");
                petLittleDog.Tag = new WizardSlotFilter(new uint[] { 0x39u, 0x3Au, 0x2Fu }, 0u, 0x500u, 0);
                AddFilterNode(petLittleDog, "★ Little Dog Blanket (0x39)", new uint[] { 0x39u }, 0u, 0x500u, 0);
                AddFilterNode(petLittleDog, "★ Little Dog BreastCollar (0x3A)", new uint[] { 0x3Au }, 0u, 0x500u, 0);
                AddFilterNode(petLittleDog, "★ Little Dog PetBody Mesh (0x2F)", new uint[] { 0x2Fu }, 0u, 0x500u, 0);
                extPets.Nodes.Add(petLittleDog);

                TreeNode petCat = new TreeNode("★ Cat Slots");
                petCat.Tag = new WizardSlotFilter(new uint[] { 0x39u, 0x3Au, 0x2Fu }, 0u, 0x300u, 0);
                AddFilterNode(petCat, "★ Cat Blanket (0x39)", new uint[] { 0x39u }, 0u, 0x300u, 0);
                AddFilterNode(petCat, "★ Cat BreastCollar (0x3A)", new uint[] { 0x3Au }, 0u, 0x300u, 0);
                AddFilterNode(petCat, "★ Cat PetBody Mesh (0x2F)", new uint[] { 0x2Fu }, 0u, 0x300u, 0);
                extPets.Nodes.Add(petCat);

                TreeNode petHorse = new TreeNode("★ Horse Slots");
                petHorse.Tag = new WizardSlotFilter(new uint[] { 0x2Fu }, 0u, 0x200u, 0);
                AddFilterNode(petHorse, "★ Horse PetBody Mesh (0x2F)", new uint[] { 0x2Fu }, 0u, 0x200u, 0);
                extPets.Nodes.Add(petHorse);

                root.Nodes.Add(extPets);

                TreeNode stdAccRoot = new TreeNode("Vanilla Accessory Slots");
                stdAccRoot.Tag = new WizardSlotFilter(null, 0u, 0u, 0);

                TreeNode stdHuman = new TreeNode("Human Slots");
                stdHuman.Tag = new WizardSlotFilter(new uint[] { 0x0Cu, 0x0Bu, 0x1Eu, 0x1Fu, 0x09u, 0x0Du, 0x20u, 0x0Eu, 0x18u, 0x19u, 0x24u, 0x25u, 0x23u, 0x26u }, 0x10u, 0x100u, 0);
                AddFilterNode(stdHuman, "Glasses (0x0C)", new uint[] { 0x0Cu }, 0x10u, 0x100u, 0);
                AddFilterNode(stdHuman, "Earrings (Paired) (0x0B)", new uint[] { 0x0Bu }, 0x10u, 0x100u, 0);
                AddFilterNode(stdHuman, "Earrings (Single L/R) (0x1E / 0x1F)", new uint[] { 0x1Eu, 0x1Fu }, 0x10u, 0x100u, 0);
                AddFilterNode(stdHuman, "Necklace (0x09)", new uint[] { 0x09u }, 0x10u, 0x100u, 0);
                AddFilterNode(stdHuman, "Bracelet / Armband (0x0D / 0x20)", new uint[] { 0x0Du, 0x20u }, 0x10u, 0x100u, 0);
                AddFilterNode(stdHuman, "Ring (0x0E)", new uint[] { 0x0Eu }, 0x10u, 0x100u, 0);
                AddFilterNode(stdHuman, "Gloves (0x18)", new uint[] { 0x18u }, 0x10u, 0x100u, 0);
                AddFilterNode(stdHuman, "Socks / Stockings (0x19)", new uint[] { 0x19u }, 0x10u, 0x100u, 0);
                AddFilterNode(stdHuman, "Dental / Fangs (0x23)", new uint[] { 0x23u }, 0x10u, 0x100u, 0);
                AddFilterNode(stdHuman, "Birth Mark (0x26)", new uint[] { 0x26u }, 0x10u, 0x100u, 0);
                AddFilterNode(stdHuman, "Left Garter (0x24)", new uint[] { 0x24u }, 0x10u, 0x100u, 0);
                AddFilterNode(stdHuman, "Right Garter (0x25)", new uint[] { 0x25u }, 0x10u, 0x100u, 0);
                stdAccRoot.Nodes.Add(stdHuman);

                TreeNode stdPets = new TreeNode("Pet Slots");
                stdPets.Tag = new WizardSlotFilter(new uint[] { 0x33u, 0x34u, 0x39u, 0x3Au }, 0u, 0u, 0);
                AddFilterNode(stdPets, "Large Dog Collar (0x33)", new uint[] { 0x33u }, 0u, 0x400u, 0);
                AddFilterNode(stdPets, "Little Dog Collar (0x33)", new uint[] { 0x33u }, 0u, 0x500u, 0);
                AddFilterNode(stdPets, "Cat Collar (0x33)", new uint[] { 0x33u }, 0u, 0x300u, 0);

                TreeNode stdHorse = new TreeNode("Horse Slots");
                stdHorse.Tag = new WizardSlotFilter(new uint[] { 0x39u, 0x3Au, 0x33u, 0x34u }, 0u, 0x200u, 0);
                AddFilterNode(stdHorse, "Horse Blanket (0x39)", new uint[] { 0x39u }, 0u, 0x200u, 0);
                AddFilterNode(stdHorse, "Horse BreastCollar (0x3A)", new uint[] { 0x3Au }, 0u, 0x200u, 0);
                AddFilterNode(stdHorse, "Horse Bridle / Halter (0x33)", new uint[] { 0x33u }, 0u, 0x200u, 0);
                AddFilterNode(stdHorse, "Horse Saddle (0x34)", new uint[] { 0x34u }, 0u, 0x200u, 0);
                stdPets.Nodes.Add(stdHorse);

                stdAccRoot.Nodes.Add(stdPets);
            //    root.Nodes.Add(stdAccRoot);

                tv.Nodes.Insert(0, stdAccRoot);
                tv.Nodes.Insert(0, root);
                root.Expand();
            //    extHuman.Expand();
                extPets.Expand();
                stdAccRoot.Expand();
            }
            else if (isMakeupPage)
            {
                TreeNode root = new TreeNode("★ SDM's CASExtensions Slots");
                root.Name = SlotTreeRootName;
                root.Tag = new WizardSlotFilter(null, 0u, 0u, 0);

                TreeNode extMakeup2D = new TreeNode("★ SDM Makeup Slots (2D)");
                extMakeup2D.Tag = new WizardSlotFilter(new uint[] { 0x1Au, 0x02u, 0x03u }, 0u, 0x100u, 1);
                AddFilterNode(extMakeup2D, "★ Mascara (0x1A)", new uint[] { 0x1Au }, 0u, 0x100u, 1);
                AddFilterNode(extMakeup2D, "★ Scalp (0x02)", new uint[] { 0x02u }, 0u, 0x100u, 1);
                AddFilterNode(extMakeup2D, "★ Face (0x03)", new uint[] { 0x03u }, 0u, 0x100u, 1);
                root.Nodes.Add(extMakeup2D);

                TreeNode extMakeup3D = new TreeNode("★ SDM Makeup Slots (3D)");
                extMakeup3D.Tag = new WizardSlotFilter(new uint[] { 0x1Au, 0x02u, 0x03u }, 0u, 0x100u, 2);
                AddFilterNode(extMakeup3D, "★ Mascara (0x1A)", new uint[] { 0x1Au }, 0u, 0x100u, 2);
                AddFilterNode(extMakeup3D, "★ Scalp (0x02)", new uint[] { 0x02u }, 0u, 0x100u, 2);
                AddFilterNode(extMakeup3D, "★ Face (0x03)", new uint[] { 0x03u }, 0u, 0x100u, 2);
                root.Nodes.Add(extMakeup3D);

                TreeNode stdMakeup = new TreeNode("Vanilla Makeup Slots");
                stdMakeup.Tag = new WizardSlotFilter(new uint[] { 0x12u, 0x13u, 0x14u, 0x11u, 0x15u, 0x16u, 0x1Bu, 0x1Cu, 0x1Du }, 0x04u, 0x100u, 1);
                AddFilterNode(stdMakeup, "Eyeshadow (0x12)", new uint[] { 0x12u }, 0x04u, 0x100u, 1);
                AddFilterNode(stdMakeup, "Eyeliner (0x13)", new uint[] { 0x13u }, 0x04u, 0x100u, 1);
                AddFilterNode(stdMakeup, "Blush (0x14)", new uint[] { 0x14u }, 0x04u, 0x100u, 1);
                AddFilterNode(stdMakeup, "Lipstick (0x11)", new uint[] { 0x11u }, 0x04u, 0x100u, 1);
                AddFilterNode(stdMakeup, "Costume Makeup (0x15)", new uint[] { 0x15u }, 0x04u, 0x100u, 1);
                AddFilterNode(stdMakeup, "Eyebrows (0x16)", new uint[] { 0x16u }, 0x04u, 0x100u, 1);
                AddFilterNode(stdMakeup, "Moles / Freckles / Weathering (0x1B / 0x1C / 0x1D)", new uint[] { 0x1Bu, 0x1Cu, 0x1Du }, 0x04u, 0x100u, 1);
            //    root.Nodes.Add(stdMakeup);

                tv.Nodes.Insert(0, root);
                tv.Nodes.Insert(0, stdMakeup);
                root.Expand();
            //    stdMakeup.Expand();
            }

            IntPtr handle = wizForm.Handle;
            if (!_hookedWizardForms.ContainsKey(handle))
            {
                _hookedWizardForms[handle] = true;
                wizForm.FormClosed += delegate { _hookedWizardForms.Remove(handle); };
                AttachSafeSlotTreeHandler(wizForm, tv);
            }
        }

        private static void AddFilterNode(TreeNode parent, string label, uint[] bodyTypes, uint reqTypeFlag, uint speciesMask, int dimMode)
        {
            TreeNode n = new TreeNode(label);
            n.Tag = new WizardSlotFilter(bodyTypes, reqTypeFlag, speciesMask, dimMode);
            parent.Nodes.Add(n);
        }

        private static bool Is3DCasp(CASP item)
        {
            if (item == null) return false;
            string name = item.str1 ?? "";
            if (name.IndexOf("2D", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (name.IndexOf("3D", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (item.clothingType == 0x39u && (item.ageFlags & 0xCF00u) == 0x200u && !name.StartsWith("ext_", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            if ((item.typeFlags & 0x1Bu) != 0) return true;
            if (item.clothingType == 0x03u) return true;
            return false;
        }

        private static void InjectAllExtendedTemplates(List<CASP> caspList)
        {
            CASP femStud = FindCasp(caspList, "afAccessoryEarringsGem") ?? FindFirstBySlot(caspList, 0x10u, 0x0Bu);
            CASP maleStud = FindCasp(caspList, "amAccessoryEarringsGemLt") ?? FindFirstBySlot(caspList, 0x10u, 0x0Cu);
            CASP femRing = FindCasp(caspList, "afAccessoryFingerEngagementRing") ?? FindCasp(caspList, "afAccessoryRingGlass01") ?? femStud;
            CASP maleRing = FindCasp(caspList, "amAccessoryRing") ?? maleStud;
            CASP femSocks = FindCasp(caspList, "afAccessoryStockings_socksAnkle") ?? femStud;
            CASP eyeliner2D = FindCasp(caspList, "afMakeupEyelinerBasic") ?? FindFirstBySlot(caspList, 0x04u, 0x13u);
            CASP blush2D = FindCasp(caspList, "afMakeupBlushHighBasic") ?? eyeliner2D;
            CASP afFaceRaw = FindCasp(caspList, "afFace");
            CASP amFaceRaw = FindCasp(caspList, "amFace");
            CASP afScalpRaw = FindCasp(caspList, "afScalp");
            CASP amScalpRaw = FindCasp(caspList, "amScalp");

            CASP fallbackPet = FindFirstPetAccessory(caspList) ?? maleStud;
            CASP dogCollarDonor = FindCasp(caspList, "adCollar") ?? fallbackPet;
            CASP dogBodyDonor = FindCasp(caspList, "adBody") ?? dogCollarDonor;
            CASP littleDogCollarDonor = FindCasp(caspList, "alCollar") ?? dogCollarDonor;
            CASP littleDogBodyDonor = FindCasp(caspList, "alBody") ?? littleDogCollarDonor;
            CASP catCollarDonor = FindCasp(caspList, "acCollar") ?? fallbackPet;
            CASP catBodyDonor = FindCasp(caspList, "acBody") ?? catCollarDonor;

            CASP horseSaddleEnglish = FindCasp(caspList, "ahSaddleEnglishRiding") ?? FindFirstBySlot(caspList, 0x08u, 0x34u) ?? fallbackPet;
            CASP horseSaddleWestern = FindCasp(caspList, "ahSaddleWesternHorseBase") ?? FindCasp(caspList, "ahSaddleWesternV2") ?? horseSaddleEnglish;
            CASP horseBridleEnglish = FindCasp(caspList, "ahBridle") ?? FindCasp(caspList, "ahBridleShow") ?? horseSaddleEnglish;
            CASP horseBridleWestern = FindCasp(caspList, "ahBridleWestern") ?? horseBridleEnglish;
            CASP foalHalter = FindCasp(caspList, "chFoalHalter");
            CASP horseBreastCollar = FindCasp(caspList, "ahBreastCollaredStandard") ?? horseSaddleEnglish;
            CASP horseBlanket2D = FindCasp(caspList, "ahBodyBlanket") ?? FindCasp(caspList, "ahBodySquarePad");
            CASP horseBodyDonor = FindCasp(caspList, "ahBody") ?? horseSaddleEnglish;

            List<CASP> injected = new List<CASP>();

            AddClone(injected, femStud, "ext_afAccessoryNoseRing_3DTemplate", 0x0Au, 0x10u, 0x00002178u);
            AddClone(injected, maleStud, "ext_amAccessoryNoseRing_3DTemplate", 0x0Au, 0x10u, 0x00001178u);

            AddClone(injected, femStud, "ext_afMascara_3DLashes_Template", 0x1Au, 0x10u, 0x00002178u);
            AddClone(injected, maleStud, "ext_amMascara_3DLashes_Template", 0x1Au, 0x10u, 0x00001178u);
            AddClone(injected, eyeliner2D, "ext_uuMakeupMascara_2DOverlay_Template", 0x1Au, 0x04u, 0x0000317Cu);

            AddClone(injected, eyeliner2D, "ext_uuMakeupScalp_2DHairbase_Template", 0x02u, 0x04u, 0x0000317Eu);
            AddClone(injected, femStud, "ext_afScalp_3DWigCASt_Template", 0x02u, 0x10u, 0x00002178u);
            AddClone(injected, maleStud, "ext_amScalp_3DWigCASt_Template", 0x02u, 0x10u, 0x00001178u);
            AddClone(injected, afScalpRaw, "ext_afScalp_RawEAMesh_Template", 0x02u, 0x10u, 0x00002138u);
            AddClone(injected, amScalpRaw, "ext_amScalp_RawEAMesh_Template", 0x02u, 0x10u, 0x00001138u);

            AddClone(injected, blush2D, "ext_uuMakeupFace_2DSkinOverlay_Template", 0x03u, 0x04u, 0x0000317Eu);
            AddClone(injected, femStud, "ext_afFace_3DMeshCASt_Template", 0x03u, 0x10u, 0x00002178u);
            AddClone(injected, maleStud, "ext_amFace_3DMeshCASt_Template", 0x03u, 0x10u, 0x00001178u);
            AddClone(injected, afFaceRaw, "ext_afFace_RawEAHead_Template", 0x03u, 0x10u, 0x00002138u);
            AddClone(injected, amFaceRaw, "ext_amFace_RawEAHead_Template", 0x03u, 0x10u, 0x00001138u);

            AddClone(injected, femRing, "ext_afAccessoryWeddingRing_Template", 0x0Fu, 0x10u, 0x00002170u);
            AddClone(injected, maleRing, "ext_amAccessoryWeddingRing_Template", 0x0Fu, 0x10u, 0x00001170u);

            AddClone(injected, femSocks, "ext_afAccessoryLeftGarter_Template", 0x24u, 0x10u, 0x00002178u);
            AddClone(injected, femSocks, "ext_afAccessoryRightGarter_Template", 0x25u, 0x10u, 0x00002178u);
            AddClone(injected, maleStud, "ext_amAccessoryLeftGarter_Template", 0x24u, 0x10u, 0x00001178u);
            AddClone(injected, maleStud, "ext_amAccessoryRightGarter_Template", 0x25u, 0x10u, 0x00001178u);
            AddClone(injected, femStud, "ext_uuAccessoryDental_3DTemplate", 0x23u, 0x10u, 0x0000317Cu);
            AddClone(injected, femStud, "ext_uuAccessoryBirthMark_Template", 0x26u, 0x10u, 0x0000317Cu);
            AddClone(injected, maleStud, "ext_afAccessoryEarringLt_Template", 0x1Eu, 0x10u, 0x00002178u);
            AddClone(injected, maleStud, "ext_afAccessoryEarringRt_Template", 0x1Fu, 0x10u, 0x00002178u);

            AddClone(injected, dogCollarDonor, "ext_adDogBlanket_3DTemplate", 0x39u, 0x08u, 0x00003060u | 0x0400u);
            AddClone(injected, dogCollarDonor, "ext_adDogBreastCollar_3DTemplate", 0x3Au, 0x08u, 0x00003060u | 0x0400u);
            AddClone(injected, dogBodyDonor, "ext_adDogPetBody_3DTemplate", 0x2Fu, 0x08u, 0x00003060u | 0x0400u);
            AddClone(injected, dogCollarDonor, "ext_adDogCollar_3DTemplate", 0x33u, 0x08u, 0x00003060u | 0x0400u);

            AddClone(injected, littleDogCollarDonor, "ext_alLittleDogBlanket_3DTemplate", 0x39u, 0x08u, 0x00003060u | 0x0500u);
            AddClone(injected, littleDogCollarDonor, "ext_alLittleDogBreastCollar_3DTemplate", 0x3Au, 0x08u, 0x00003060u | 0x0500u);
            AddClone(injected, littleDogBodyDonor, "ext_alLittleDogPetBody_3DTemplate", 0x2Fu, 0x08u, 0x00003060u | 0x0500u);
            AddClone(injected, littleDogCollarDonor, "ext_alLittleDogCollar_3DTemplate", 0x33u, 0x08u, 0x00003060u | 0x0500u);

            AddClone(injected, catCollarDonor, "ext_acCatBlanket_3DTemplate", 0x39u, 0x08u, 0x00003060u | 0x0300u);
            AddClone(injected, catCollarDonor, "ext_acCatBreastCollar_3DTemplate", 0x3Au, 0x08u, 0x00003060u | 0x0300u);
            AddClone(injected, catBodyDonor, "ext_acCatPetBody_3DTemplate", 0x2Fu, 0x08u, 0x00003060u | 0x0300u);
            AddClone(injected, catCollarDonor, "ext_acCatCollar_3DTemplate", 0x33u, 0x08u, 0x00003060u | 0x0300u);

            AddClone(injected, horseBodyDonor, "ext_ahHorsePetBody_3DTemplate", 0x2Fu, 0x08u, 0x00003060u | 0x0200u);
            AddClone(injected, horseSaddleEnglish, "ext_ahHorseBlanket_3DTemplate", 0x39u, 0x08u, 0x00003060u | 0x0200u);
            AddClone(injected, horseBlanket2D, "ext_ahHorseBlanket_2DOverlay_Template", 0x39u, 0x08u, 0x00003060u | 0x0200u);
            AddClone(injected, horseBreastCollar, "ext_ahHorseBreastCollar_3DTemplate", 0x3Au, 0x08u, 0x00003060u | 0x0200u);
            AddClone(injected, horseBridleEnglish, "ext_ahHorseBridle_English_3DTemplate", 0x33u, 0x08u, 0x00003060u | 0x0200u);
            AddClone(injected, horseBridleWestern, "ext_ahHorseBridle_Western_3DTemplate", 0x33u, 0x08u, 0x00003060u | 0x0200u);
            AddClone(injected, foalHalter, "ext_chFoalHalter_3DTemplate", 0x33u, 0x08u, 0x00003004u | 0x0200u);
            AddClone(injected, horseSaddleEnglish, "ext_ahHorseSaddle_English_3DTemplate", 0x34u, 0x08u, 0x00003060u | 0x0200u);
            AddClone(injected, horseSaddleWestern, "ext_ahHorseSaddle_Western_3DTemplate", 0x34u, 0x08u, 0x00003060u | 0x0200u);

            for (int i = injected.Count - 1; i >= 0; i--)
            {
                caspList.Insert(0, injected[i]);
            }
        }

        private static CASP FindCasp(List<CASP> list, string name)
        {
            for (int i = 0; i < list.Count; i++)
            {
                CASP c = list[i];
                if (c != null && !string.IsNullOrEmpty(c.str1) &&
                    c.str1.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    return c;
                }
            }
            return null;
        }

        private static CASP FindFirstBySlot(List<CASP> list, uint reqTypeFlag, uint clothingType)
        {
            for (int i = 0; i < list.Count; i++)
            {
                CASP c = list[i];
                if (c != null && (c.typeFlags & reqTypeFlag) != 0 && c.clothingType == clothingType)
                {
                    return c;
                }
            }
            return null;
        }

        private static CASP FindFirstPetAccessory(List<CASP> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                CASP c = list[i];
                if (c != null && (c.clothingType == 0x39u || c.clothingType == 0x3Au || c.clothingType == 0x33u))
                {
                    return c;
                }
            }
            return null;
        }

        private static void AddClone(List<CASP> dst, CASP donor, string newName, uint clothingType, uint typeFlags, uint ageGenderSpecies)
        {
            if (donor == null) return;
            CASP clone = donor.Clone() as CASP;
            if (clone == null) return;
            clone.clothingType = clothingType;
            clone.typeFlags = typeFlags;
            clone.ageFlags = ageGenderSpecies;
            clone.clothingCategoryFlags = 0x0004013Eu;
            clone.str1 = newName;
            dst.Add(clone);
        }

        private void AttachSafeSlotTreeHandler(Form wizForm, TreeView tv)
        {
            MethodInfo origHandlerMethod = FindTreeViewAfterSelectMethod(wizForm.GetType());
            TreeViewEventHandler origDel = null;
            if (origHandlerMethod != null)
            {
                origDel = (TreeViewEventHandler)Delegate.CreateDelegate(typeof(TreeViewEventHandler), wizForm, origHandlerMethod);
                tv.AfterSelect -= origDel;
            }

            tv.AfterSelect += delegate(object sender, TreeViewEventArgs e)
            {
                if (e.Node != null && e.Node.Tag is WizardSlotFilter)
                {
                    PopulateWizardSlotItems(wizForm, tv, (WizardSlotFilter)e.Node.Tag);
                    return;
                }
                if (origDel != null)
                {
                    origDel(sender, e);
                }
            };
        }

        private static void PopulateWizardSlotItems(Form wizForm, TreeView tv, WizardSlotFilter filter)
        {
            const BindingFlags iFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            ListView lv = FindControlByName(wizForm, "items") as ListView;
            if (lv == null && tv != null && tv.Parent != null && tv.Parent.Parent != null)
            {
                lv = FindFirstControlOfType(tv.Parent.Parent, typeof(ListView)) as ListView;
            }
            if (lv == null) return;

            lv.Clear();
            lv.Groups.Clear();

            Control wizardCtrl = FindControlByName(wizForm, "wizard") ?? FindControlWithProperty(wizForm, "NextEnabled");
            if (wizardCtrl != null)
            {
                PropertyInfo nextProp = wizardCtrl.GetType().GetProperty("NextEnabled", iFlags);
                if (nextProp != null && nextProp.CanWrite) nextProp.SetValue(wizardCtrl, false, null);
            }

            if (filter == null || filter.BodyTypes == null || filter.BodyTypes.Length == 0)
            {
                return;
            }

            FieldInfo listField = FindStaticCaspListField(wizForm.GetType());
            List<CASP> caspList = listField != null ? (listField.GetValue(null) as List<CASP>) : null;
            if (caspList == null) return;

            ImageList imgList = new ImageList();
            imgList.ImageSize = new Size(100, 100);
            imgList.ColorDepth = ColorDepth.Depth32Bit;

            Dictionary<uint, ListViewGroup> groups = new Dictionary<uint, ListViewGroup>();

            int idx = 0;
            for (int i = 0; i < caspList.Count; i++)
            {
                CASP item = caspList[i];
                if (item == null) continue;

                if (filter.ReqTypeFlag != 0 && (item.typeFlags & filter.ReqTypeFlag) == 0) continue;

                if (filter.DimMode == 1 && Is3DCasp(item)) continue;
                if (filter.DimMode == 2 && !Is3DCasp(item)) continue;

                if (filter.SpeciesMask != 0)
                {
                    uint sp = item.ageFlags & 0xCF00u;
                    if (sp == 0) sp = 0x100u;
                    if (sp != filter.SpeciesMask) continue;
                }

                bool match = false;
                for (int k = 0; k < filter.BodyTypes.Length; k++)
                {
                    if (item.clothingType == filter.BodyTypes[k]) { match = true; break; }
                }
                if (!match) continue;

                ListViewGroup grp;
                if (!groups.TryGetValue(item.clothingType, out grp))
                {
                    string gTitle = string.Format("{0} (0x{1:X2} / {1})", (CASP.ClothingType)item.clothingType, item.clothingType);
                    grp = new ListViewGroup(gTitle);
                    groups[item.clothingType] = grp;
                    lv.Groups.Add(grp);
                }

                bool isTemplate = item.str1 != null && item.str1.StartsWith("ext_", StringComparison.OrdinalIgnoreCase);
                Bitmap bmp = RenderSlotBadgeBitmap(item, isTemplate);
                imgList.Images.Add(bmp);

                string label = item.str1 ?? "Unnamed";
                if (isTemplate) label = label.Substring(4);
                ListViewItem lvi = new ListViewItem(label, grp);
                lvi.ImageIndex = idx++;
                lvi.Tag = item;
                lv.Items.Add(lvi);
            }

            lv.LargeImageList = imgList;
        }

        private static Bitmap RenderSlotBadgeBitmap(CASP item, bool isTemplate)
        {
            Bitmap bmp = new Bitmap(100, 100);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                Color bg = isTemplate ? Color.FromArgb(34, 48, 66) : Color.FromArgb(42, 44, 52);
                Color border = isTemplate ? Color.FromArgb(100, 181, 246) : Color.FromArgb(120, 128, 148);
                g.Clear(bg);
                using (Pen pen = new Pen(border, 2f))
                {
                    g.DrawRectangle(pen, 3, 3, 93, 93);
                }

                uint sp = item.ageFlags & 0xCF00u;
                string spTag = sp == 0x400u ? "DOG" : (sp == 0x500u ? "LITTLE DOG" : (sp == 0x300u ? "CAT" : (sp == 0x200u ? "HORSE" : (isTemplate ? "TEMPLATE" : "GAME"))));
                using (Font tagFont = new Font("Segoe UI", 7.5f, FontStyle.Bold))
                using (Brush tagBrush = new SolidBrush(border))
                {
                    g.DrawString(spTag, tagFont, tagBrush, new PointF(8, 8));
                }

                using (Font mainFont = new Font("Segoe UI", 8.5f, FontStyle.Bold))
                using (Brush mainBrush = new SolidBrush(Color.FromArgb(232, 236, 244)))
                {
                    string slotStr = string.Format("0x{0:X2}\n{1}", item.clothingType, (CASP.ClothingType)item.clothingType);
                    g.DrawString(slotStr, mainFont, mainBrush, new RectangleF(8, 28, 84, 44));
                }

                string modeTag = Is3DCasp(item) ? "3D / Mesh" : "2D / Overlay";
                using (Font subFont = new Font("Segoe UI", 7.5f, FontStyle.Regular))
                using (Brush subBrush = new SolidBrush(Color.FromArgb(170, 180, 198)))
                {
                    g.DrawString(modeTag, subFont, subBrush, new PointF(8, 76));
                }
            }
            return bmp;
        }

        private void OpenSlotHelperDialog()
        {
            try
            {
                IProjectModel projModel = Workshop != null ? Workshop.GetCurrentProjectModel() : null;
                IWorkshopProject proj = projModel != null ? projModel.GetCurrentProject() : null;
                DBPF pkg = proj != null ? (proj.CurrentPackage as DBPF) : null;
                if (pkg == null)
                {
                    MessageBox.Show("Open or create a CAS project first.", "CAS Extended Slots Helper");
                    return;
                }

                CASP casp = FindProjectCasp(pkg, projModel);
                if (casp == null)
                {
                    MessageBox.Show("Active project does not contain a CASP resource.", "CAS Extended Slots Helper");
                    return;
                }

                using (Form dlg = BuildHelperDialog(projModel, proj, pkg, casp))
                {
                    dlg.ShowDialog(Workshop.GetParentForm());
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("CAS Extended Slots Helper error:\n" + ex, "CAS Extended Slots Helper", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private Form BuildHelperDialog(IProjectModel projModel, IWorkshopProject proj, DBPF pkg, CASP casp)
        {
            Form dlg = new Form();
            dlg.Text = "CAS Extended Slots & Bone Helper (CASextensions)";
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.MaximizeBox = false;
            dlg.MinimizeBox = false;
            dlg.StartPosition = FormStartPosition.CenterParent;
            dlg.ClientSize = new Size(460, 300);
            dlg.Font = new Font("Segoe UI", 9f);

            uint curSpecies = casp.ageFlags & 0xCF00u;
            if (curSpecies == 0) curSpecies = 0x100u;

            Label curLbl = new Label();
            curLbl.AutoSize = true;
            curLbl.Location = new Point(16, 14);
            curLbl.Text = string.Format(
                "Current CASP: {0} (0x{1:X2})  |  TypeFlags: 0x{2:X2}  |  Species: {3}",
                (CASP.ClothingType)casp.clothingType,
                casp.clothingType,
                casp.typeFlags,
                (CASP.Species)curSpecies);
            dlg.Controls.Add(curLbl);

            Label slotLbl = new Label();
            slotLbl.AutoSize = true;
            slotLbl.Location = new Point(16, 44);
            slotLbl.Text = "Target BodyType Slot (Human & Pet CASextensions):";
            dlg.Controls.Add(slotLbl);

            ComboBox slotCombo = new ComboBox();
            slotCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            slotCombo.Location = new Point(16, 66);
            slotCombo.Size = new Size(428, 24);
            SlotOption[] slots = new SlotOption[]
            {
                new SlotOption("★ NoseRing (0x0A / 10) [Accessory]", CASP.ClothingType.NoseRing, CASP.Type.Accessories),
                new SlotOption("★ Mascara (3D) (0x1A / 26) [Accessory TypeFlags]", CASP.ClothingType.Mascara, CASP.Type.Accessories),
                new SlotOption("★ Mascara (2D) (0x1A / 26) [Face TypeFlags]", CASP.ClothingType.Mascara, CASP.Type.Face),
                new SlotOption("★ Scalp (3D) (0x02 / 2) [Accessory TypeFlags]", CASP.ClothingType.Scalp, CASP.Type.Accessories),
                new SlotOption("★ Scalp (2D) (0x02 / 2) [Face TypeFlags]", CASP.ClothingType.Scalp, CASP.Type.Face),
                new SlotOption("★ Face (3D/2D) (0x03 / 3) [Face]", CASP.ClothingType.Face, CASP.Type.Face),
                new SlotOption("★ WeddingRing (0x0F / 15)", CASP.ClothingType.WeddingRing, CASP.Type.Accessories),
                new SlotOption("★ LeftGarter (0x24 / 36)", CASP.ClothingType.LeftGarter, CASP.Type.Accessories),
                new SlotOption("★ RightGarter (0x25 / 37)", CASP.ClothingType.RightGarter, CASP.Type.Accessories),
                new SlotOption("★ PetBlanket (0x39 / 57)", CASP.ClothingType.PetBlanket, CASP.Type.Body),
                new SlotOption("★ PetBreastCollar (0x3A / 58)", CASP.ClothingType.PetBreastCollar, CASP.Type.Body),
                new SlotOption("★ PetBody (0x2F / 47)", CASP.ClothingType.PetBody, CASP.Type.Body),
                new SlotOption("PetBridle / Collar (0x33 / 51)", CASP.ClothingType.PetBridle, CASP.Type.Body),
                new SlotOption("PetSaddle (0x34 / 52)", CASP.ClothingType.PetSaddle, CASP.Type.Body),
                new SlotOption("Glasses (0x0C / 12)", CASP.ClothingType.Glasses, CASP.Type.Accessories),
                new SlotOption("Earrings (0x0B / 11)", CASP.ClothingType.Earrings, CASP.Type.Accessories),
                new SlotOption("LeftEarring (0x1E / 30)", CASP.ClothingType.LeftEarring, CASP.Type.Accessories),
                new SlotOption("RightEarring (0x1F / 31)", CASP.ClothingType.RightEarring, CASP.Type.Accessories),
                new SlotOption("Necklace (0x09 / 9)", CASP.ClothingType.Necklace, CASP.Type.Accessories),
                new SlotOption("Dental (0x23 / 35)", CASP.ClothingType.Dental, CASP.Type.Accessories),
                new SlotOption("BirthMark (0x26 / 38)", CASP.ClothingType.BirthMark, CASP.Type.Accessories)
            };
            slotCombo.Items.AddRange(slots);
            slotCombo.SelectedIndex = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                if ((uint)slots[i].Slot == casp.clothingType)
                {
                    slotCombo.SelectedIndex = i;
                    break;
                }
            }
            dlg.Controls.Add(slotCombo);

            Label spLbl = new Label();
            spLbl.AutoSize = true;
            spLbl.Location = new Point(16, 104);
            spLbl.Text = "Target Species:";
            dlg.Controls.Add(spLbl);

            ComboBox spCombo = new ComboBox();
            spCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            spCombo.Location = new Point(16, 126);
            spCombo.Size = new Size(220, 24);
            SpeciesOption[] spOpts = new SpeciesOption[]
            {
                new SpeciesOption("Human (0x0100)", 0x0100u),
                new SpeciesOption("Large Dog (0x0400)", 0x0400u),
                new SpeciesOption("Little Dog (0x0500)", 0x0500u),
                new SpeciesOption("Cat (0x0300)", 0x0300u),
                new SpeciesOption("Horse (0x0200)", 0x0200u)
            };
            spCombo.Items.AddRange(spOpts);
            spCombo.SelectedIndex = 0;
            for (int i = 0; i < spOpts.Length; i++)
            {
                if (spOpts[i].Flag == curSpecies) { spCombo.SelectedIndex = i; break; }
            }
            dlg.Controls.Add(spCombo);

            CheckBox rerigChk = new CheckBox();
            rerigChk.AutoSize = true;
            rerigChk.Location = new Point(16, 168);
            rerigChk.Text = "Also bind 100% of mesh vertices (all LOD GEOMs) to bone:";
            dlg.Controls.Add(rerigChk);

            ComboBox boneCombo = new ComboBox();
            boneCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            boneCombo.Location = new Point(16, 192);
            boneCombo.Size = new Size(428, 24);
            boneCombo.Enabled = false;
            BoneOption[] bones = new BoneOption[]
            {
                new BoneOption("b__LeftNostril__   (Left Nostril Piercing)", "b__LeftNostril__", null),
                new BoneOption("b__RightNostril__  (Right Nostril Piercing)", "b__RightNostril__", null),
                new BoneOption("b__NoseTip__       (Septum / Nose Tip)", "b__NoseTip__", null),
                new BoneOption("b__NoseBridge__    (Nose Bridge Piercing)", "b__NoseBridge__", null),
                new BoneOption("Auto Split Upper Eyelids (X>=0 -> b__LeftUpLid__, X<0 -> b__RightUpLid__)", "b__LeftUpLid__", "b__RightUpLid__"),
                new BoneOption("Auto Split Lower Eyelids (X>=0 -> b__LeftLoLid__, X<0 -> b__RightLoLid__)", "b__LeftLoLid__", "b__RightLoLid__"),
                new BoneOption("b__LeftOutBrow__   (Left Outer Eyebrow Piercing)", "b__LeftOutBrow__", null),
                new BoneOption("b__RightOutBrow__  (Right Outer Eyebrow Piercing)", "b__RightOutBrow__", null),
                new BoneOption("b__LoLip__         (Center Labret / Lower Lip Piercing)", "b__LoLip__", null),
                new BoneOption("b__LeftLoLip__     (Left Lower Lip / Snakebite Piercing)", "b__LeftLoLip__", null),
                new BoneOption("b__RightLoLip__    (Right Lower Lip / Snakebite Piercing)", "b__RightLoLip__", null),
                new BoneOption("b__UpLip__         (Medusa / Upper Lip Piercing)", "b__UpLip__", null),
                new BoneOption("b__Hat_grip__      (0x4952E727 — aWT Sliders)", "b__Hat_grip__", null),
                new BoneOption("b__Glasses__       (0x12EDC5C3 — Glasses Bone)", "b__Glasses__", null),
                new BoneOption("b__HeadNew__       (0x6E191ACB — Static Head Bone)", "b__HeadNew__", null)
            };
            boneCombo.Items.AddRange(bones);
            boneCombo.SelectedIndex = 0;
            rerigChk.CheckedChanged += delegate { boneCombo.Enabled = rerigChk.Checked; };
            dlg.Controls.Add(boneCombo);

            Button applyBtn = new Button();
            applyBtn.Text = "Apply to Project";
            applyBtn.Size = new Size(132, 30);
            applyBtn.Location = new Point(216, 250);
            applyBtn.UseVisualStyleBackColor = true;
            applyBtn.Click += delegate
            {
                SlotOption chosenSlot = slotCombo.SelectedItem as SlotOption;
                SpeciesOption chosenSp = spCombo.SelectedItem as SpeciesOption;
                if (chosenSlot == null || chosenSp == null) return;

                casp.typeFlags = (uint)chosenSlot.PartType;
                casp.clothingType = (uint)chosenSlot.Slot;
                casp.ageFlags = (casp.ageFlags & ~0xCF00u) | chosenSp.Flag;

                SetMember(projModel, "Type", chosenSlot.PartType);
                SetMember(projModel, "ClothingType", chosenSlot.Slot);
                SetMember(projModel, "Species", (CASP.Species)chosenSp.Flag);

                Control gridCtrl = FindControlByName(Workshop.GetParentForm(), "caspPropertyGrid");
                if (gridCtrl != null)
                {
                    MethodInfo refresh = gridCtrl.GetType().GetMethod("Refresh", Type.EmptyTypes);
                    if (refresh != null) refresh.Invoke(gridCtrl, null);
                    gridCtrl.Invalidate(true);
                }

                int geomsUpdated = 0;
                int vertsUpdated = 0;
                string boneMsg = "";
                if (rerigChk.Checked)
                {
                    BoneOption chosenBone = boneCombo.SelectedItem as BoneOption;
                    if (chosenBone != null)
                    {
                        RebindAllProjectGeoms(pkg, chosenBone, out geomsUpdated, out vertsUpdated);
                        boneMsg = chosenBone.RightBoneName != null
                            ? string.Format("\nAuto-split {0} GEOM(s) ({1} verts) -> {2} / {3}.",
                                geomsUpdated, vertsUpdated, chosenBone.LeftBoneName, chosenBone.RightBoneName)
                            : string.Format("\nRe-weighted {0} GEOM(s) ({1} verts) -> {2} (0x{3:X8}).",
                                geomsUpdated, vertsUpdated, chosenBone.LeftBoneName, chosenBone.LeftHash);
                    }
                }

                proj.HasChanges = true;
                Workshop.RefreshView();

                MessageBox.Show(
                    dlg,
                    string.Format("Updated CASP -> Slot: {0} (0x{1:X2}), TypeFlags: 0x{2:X2}, Species: 0x{3:X4}.{4}",
                        chosenSlot.Slot, (uint)chosenSlot.Slot, (uint)chosenSlot.PartType, chosenSp.Flag, boneMsg),
                    "CASP Slot Updated",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
            };
            dlg.Controls.Add(applyBtn);

            Button cancelBtn = new Button();
            cancelBtn.Text = "Close";
            cancelBtn.Size = new Size(88, 30);
            cancelBtn.Location = new Point(356, 250);
            cancelBtn.UseVisualStyleBackColor = true;
            cancelBtn.Click += delegate { dlg.Close(); };
            dlg.Controls.Add(cancelBtn);

            dlg.AcceptButton = applyBtn;
            dlg.CancelButton = cancelBtn;
            return dlg;
        }

        public static CASP FindProjectCasp(DBPF pkg, IProjectModel projModel)
        {
            if (projModel != null)
            {
                FieldInfo[] fields = projModel.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                for (int i = 0; i < fields.Length; i++)
                {
                    if (fields[i].FieldType == typeof(CASP))
                    {
                        CASP c = fields[i].GetValue(projModel) as CASP;
                        if (c != null) return c;
                    }
                }
            }

            if (pkg != null)
            {
                List<ResKey> keys = pkg.SearchEntries(new ResKey(DBPFType.CASP));
                if (keys != null && keys.Count > 0)
                {
                    return pkg.GetEntry(keys[0]) as CASP;
                }
            }
            return null;
        }

        private static void RebindAllProjectGeoms(DBPF pkg, BoneOption boneOpt, out int geomCount, out int vertCount)
        {
            geomCount = 0;
            vertCount = 0;
            ArrayList allKeys = pkg.GetResKeys();
            if (allKeys == null) return;

            bool splitLR = !string.IsNullOrEmpty(boneOpt.RightBoneName);

            for (int i = 0; i < allKeys.Count; i++)
            {
                ResKey rk = allKeys[i] as ResKey;
                if (rk == null || rk.TypeId != (uint)DBPFType.GEOM) continue;

                Geometry geoEntry = pkg.GetEntry(rk) as Geometry;
                if (geoEntry == null || geoEntry.Entries == null) continue;

                bool touched = false;
                for (int j = 0; j < geoEntry.Entries.Count; j++)
                {
                    GEOM geom = geoEntry.Entries[j] as GEOM;
                    if (geom == null || geom.vertices == null) continue;

                    if (geom.boneHashes == null)
                    {
                        geom.boneHashes = new List<uint>();
                    }
                    geom.boneHashes.Clear();
                    geom.boneHashes.Add(boneOpt.LeftHash);
                    if (splitLR)
                    {
                        geom.boneHashes.Add(boneOpt.RightHash);
                    }

                    for (int v = 0; v < geom.vertices.Count; v++)
                    {
                        GEOM.GEOMVertex vx = geom.vertices[v];
                        byte bIdx = (splitLR && vx.posX < 0f) ? (byte)1 : (byte)0;
                        vx.boneAssignment = new byte[4] { bIdx, 0, 0, 0 };
                        vx.boneWeights = new float[4] { 1f, 0f, 0f, 0f };
                        vertCount++;
                    }
                    geomCount++;
                    touched = true;
                }

                if (touched)
                {
                    byte[] serialized = geoEntry.Serialize();
                    if (serialized != null)
                    {
                        geoEntry.SetData(serialized);
                    }
                }
            }
        }

        public static uint Fnv32Lower(string s)
        {
            uint h = 0x811C9DC5u;
            string low = s.ToLowerInvariant();
            for (int i = 0; i < low.Length; i++)
            {
                h *= 0x01000193u;
                h ^= (byte)low[i];
            }
            return h;
        }

        private static Control FindControlByName(Control root, string name)
        {
            if (root == null) return null;
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control c = root.Controls[i];
                if (c.Name == name) return c;
                Control sub = FindControlByName(c, name);
                if (sub != null) return sub;
            }
            return null;
        }

        private static Control FindFirstControlOfType(Control root, Type targetType)
        {
            if (root == null) return null;
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control c = root.Controls[i];
                if (targetType.IsAssignableFrom(c.GetType())) return c;
                Control sub = FindFirstControlOfType(c, targetType);
                if (sub != null) return sub;
            }
            return null;
        }

        private static Control FindControlWithProperty(Control root, string propName)
        {
            if (root == null) return null;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control c = root.Controls[i];
                if (c.GetType().GetProperty(propName, flags) != null) return c;
                Control sub = FindControlWithProperty(c, propName);
                if (sub != null) return sub;
            }
            return null;
        }

        private static object GetMember(object obj, string name)
        {
            if (obj == null) return null;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type t = obj.GetType();
            PropertyInfo p = t.GetProperty(name, flags);
            if (p != null) return p.GetValue(obj, null);
            FieldInfo f = t.GetField(name, flags);
            if (f != null) return f.GetValue(obj);
            return null;
        }

        private static void SetMember(object obj, string name, object val)
        {
            if (obj == null) return;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type t = obj.GetType();
            PropertyInfo p = t.GetProperty(name, flags);
            if (p != null && p.CanWrite)
            {
                try
                {
                    object converted = p.PropertyType.IsEnum ? Enum.ToObject(p.PropertyType, Convert.ToUInt32(val)) : val;
                    p.SetValue(obj, converted, null);
                    return;
                }
                catch { }
            }
            FieldInfo f = t.GetField(name, flags);
            if (f != null)
            {
                try
                {
                    object converted = f.FieldType.IsEnum ? Enum.ToObject(f.FieldType, Convert.ToUInt32(val)) : val;
                    f.SetValue(obj, converted);
                }
                catch { }
            }
        }

        private sealed class WizardSlotFilter
        {
            public readonly uint[] BodyTypes;
            public readonly uint ReqTypeFlag;
            public readonly uint SpeciesMask;
            public readonly int DimMode;

            public WizardSlotFilter(uint[] bodyTypes, uint reqTypeFlag, uint speciesMask, int dimMode)
            {
                BodyTypes = bodyTypes;
                ReqTypeFlag = reqTypeFlag;
                SpeciesMask = speciesMask;
                DimMode = dimMode;
            }
        }

        private sealed class SlotOption
        {
            public readonly string Label;
            public readonly CASP.ClothingType Slot;
            public readonly CASP.Type PartType;

            public SlotOption(string label, CASP.ClothingType slot, CASP.Type partType)
            {
                Label = label;
                Slot = slot;
                PartType = partType;
            }

            public override string ToString()
            {
                return Label;
            }
        }

        private sealed class SpeciesOption
        {
            public readonly string Label;
            public readonly uint Flag;

            public SpeciesOption(string label, uint flag)
            {
                Label = label;
                Flag = flag;
            }

            public override string ToString()
            {
                return Label;
            }
        }

        private sealed class BoneOption
        {
            public readonly string Label;
            public readonly string LeftBoneName;
            public readonly string RightBoneName;
            public readonly uint LeftHash;
            public readonly uint RightHash;

            public BoneOption(string label, string leftBone, string rightBone)
            {
                Label = label;
                LeftBoneName = leftBone;
                RightBoneName = rightBone;
                LeftHash = Fnv32Lower(leftBone);
                RightHash = !string.IsNullOrEmpty(rightBone) ? Fnv32Lower(rightBone) : 0u;
            }

            public override string ToString()
            {
                return Label;
            }
        }
    }
}
