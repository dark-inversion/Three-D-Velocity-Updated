/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
using System;
using System.IO;
using System.Text;
using System.Net;
using System.Threading;
using System.Windows.Forms;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Input;
using System.Collections;
using System.Collections.Generic;
using BPCSharedComponent.Platform;
using System.Reflection;
using System.Globalization;
using System.Security.Authentication;
using System.Runtime.InteropServices;

namespace TDV
{
	/// <summary>
	/// The game window on Windows (WinForms). The game itself runs in GameFlow on its own thread.
	/// </summary>
	public class GUI : System.Windows.Forms.Form, IGameWindow
	{
		private String chatTitle;
		private String history;
		private String defaultText;
		public delegate void getInputHandler();
		public delegate void commitMembersHandler(ChatRoomMember[] members);
		public delegate void addMemberHandler(ChatRoomMember member);
		public delegate void removeMemberHandler(ChatRoomMember member);
		public delegate void waitCursorStartHandler();
		public delegate void waitCursorStopHandler();
		private string input;
		private Object lockObject;
		private bool inChat = false;
		private bool shutDownAndInstall = false;
		private bool pressedEnter;
		private bool pwd = false;
		private TableLayoutPanel tableLayoutPanel1;
		private Button BtnLeave;
		private Button BtnSend;
		private TextBox TxtHistory;
		private TextBox TxtChat;
		private ListBox lstWho;
		private ProgressBar progressBar1;
		private Thread runner;
		// Runtime-only state; the WinForms designer must not save it into the form's code.
		[System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
		public bool inputBoxEnabled
		{
			get { return textBox1.Enabled; }
			set { textBox1.Enabled = value; }
		}

		#region " Windows Form Designer generated code "

		public GUI()
			: base()
		{
			//This call is required by the Windows Form Designer.
			InitializeComponent();
			UseWaitCursor = true;
			Name = " Three-D Velocity";
			lockObject = new Object();
			if (!Common.isValidLicense())
				Name += " - Demonstration";
			else
				Name += " - registered by " + Common.getLicensedName();
			Text = Name;
			this.Show();
			this.BringToFront();
			Common.gameHasFocus = true;
			Common.mainGUI = this;
			Common.guiHandle = this.Handle;
			DSound.initialize(Addendums.File.commonAppPath);
			DXInput.DInputInit(this.Handle);
			this.Deactivate += new EventHandler(GUI_Deactivate);
			this.Activated += new EventHandler(GUI_Activated);
			this.FormClosing += new FormClosingEventHandler(GUI_FormClosing);
			textBox1.KeyDown += new KeyEventHandler(textBox1_KeyDown);

			runner = new Thread(GameFlow.startGame);
			UseWaitCursor = false;
			runner.Start();
			//start everything on a new thread so the form can
			//run its message loop
		}

		//Form overrides dispose to clean up the component list.
		protected override void Dispose(bool disposing)
		{
			if (disposing) {
			}
			base.Dispose(disposing);
		}



		//Required by the Windows Form Designer
		public TextBox textBox1;
		//NOTE: The following procedure is required by the Windows Form Designer
		//It can be modified using the Windows Form Designer.  
		//Do not modify it using the code editor.
		[System.Diagnostics.DebuggerStepThrough()]
		private void InitializeComponent()
		{
			this.textBox1 = new System.Windows.Forms.TextBox();
			this.tableLayoutPanel1 = new System.Windows.Forms.TableLayoutPanel();
			this.lstWho = new System.Windows.Forms.ListBox();
			this.BtnLeave = new System.Windows.Forms.Button();
			this.BtnSend = new System.Windows.Forms.Button();
			this.TxtHistory = new System.Windows.Forms.TextBox();
			this.TxtChat = new System.Windows.Forms.TextBox();
			this.progressBar1 = new System.Windows.Forms.ProgressBar();
			this.tableLayoutPanel1.SuspendLayout();
			this.SuspendLayout();
			// 
			// textBox1
			// 
			this.textBox1.AcceptsReturn = true;
			this.textBox1.CausesValidation = false;
			this.textBox1.ImeMode = System.Windows.Forms.ImeMode.NoControl;
			this.textBox1.Location = new System.Drawing.Point(270, 128);
			this.textBox1.Name = "textBox1";
			this.textBox1.Size = new System.Drawing.Size(362, 20);
			this.textBox1.TabIndex = 0;
			this.textBox1.TabStop = false;
			this.textBox1.Visible = false;
			this.textBox1.TextChanged += new System.EventHandler(this.textBox1_TextChanged);
			// 
			// tableLayoutPanel1
			// 
			this.tableLayoutPanel1.CausesValidation = false;
			this.tableLayoutPanel1.ColumnCount = 2;
			this.tableLayoutPanel1.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 50F));
			this.tableLayoutPanel1.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 50F));
			this.tableLayoutPanel1.Controls.Add(this.lstWho);
			this.tableLayoutPanel1.Controls.Add(this.BtnLeave);
			this.tableLayoutPanel1.Controls.Add(this.BtnSend);
			this.tableLayoutPanel1.Controls.Add(this.TxtHistory);
			this.tableLayoutPanel1.Controls.Add(this.TxtChat);
			this.tableLayoutPanel1.Location = new System.Drawing.Point(16, 16);
			this.tableLayoutPanel1.Name = "tableLayoutPanel1";
			this.tableLayoutPanel1.RowCount = 3;
			this.tableLayoutPanel1.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 50F));
			this.tableLayoutPanel1.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 50F));
			this.tableLayoutPanel1.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 20F));
			this.tableLayoutPanel1.Size = new System.Drawing.Size(248, 251);
			this.tableLayoutPanel1.TabIndex = 4;
			// 
			// lstWho
			// 
			this.lstWho.AccessibleName = "Participants";
			this.lstWho.FormattingEnabled = true;
			this.lstWho.Location = new System.Drawing.Point(3, 3);
			this.lstWho.Name = "lstWho";
			this.lstWho.Size = new System.Drawing.Size(94, 30);
			this.lstWho.Sorted = true;
			this.lstWho.TabIndex = 6;
			this.lstWho.Visible = false;
			// 
			// BtnLeave
			// 
			this.BtnLeave.CausesValidation = false;
			this.BtnLeave.DialogResult = System.Windows.Forms.DialogResult.Cancel;
			this.BtnLeave.Location = new System.Drawing.Point(127, 3);
			this.BtnLeave.Name = "BtnLeave";
			this.BtnLeave.Size = new System.Drawing.Size(75, 14);
			this.BtnLeave.TabIndex = 7;
			this.BtnLeave.TabStop = false;
			this.BtnLeave.Text = "Leave";
			this.BtnLeave.UseVisualStyleBackColor = true;
			this.BtnLeave.Visible = false;
			this.BtnLeave.Click += new System.EventHandler(this.BtnLeave_Click);
			// 
			// BtnSend
			// 
			this.BtnSend.AccessibleDescription = "Send the chat message";
			this.BtnSend.AccessibleRole = System.Windows.Forms.AccessibleRole.PushButton;
			this.BtnSend.DialogResult = System.Windows.Forms.DialogResult.OK;
			this.BtnSend.Location = new System.Drawing.Point(3, 118);
			this.BtnSend.Name = "BtnSend";
			this.BtnSend.Size = new System.Drawing.Size(75, 14);
			this.BtnSend.TabIndex = 6;
			this.BtnSend.TabStop = false;
			this.BtnSend.Text = "Send";
			this.BtnSend.UseVisualStyleBackColor = true;
			this.BtnSend.Visible = false;
			this.BtnSend.Click += new System.EventHandler(this.BtnSend_Click);
			// 
			// TxtHistory
			// 
			this.TxtHistory.CausesValidation = false;
			this.TxtHistory.Location = new System.Drawing.Point(127, 118);
			this.TxtHistory.Multiline = true;
			this.TxtHistory.Name = "TxtHistory";
			this.TxtHistory.ReadOnly = true;
			this.TxtHistory.ScrollBars = System.Windows.Forms.ScrollBars.Both;
			this.TxtHistory.Size = new System.Drawing.Size(94, 20);
			this.TxtHistory.TabIndex = 5;
			this.TxtHistory.Visible = false;
			// 
			// TxtChat
			// 
			this.TxtChat.AccessibleDescription = "";
			this.TxtChat.AccessibleName = "Message";
			this.TxtChat.Location = new System.Drawing.Point(3, 233);
			this.TxtChat.Name = "TxtChat";
			this.TxtChat.Size = new System.Drawing.Size(94, 20);
			this.TxtChat.TabIndex = 4;
			this.TxtChat.Visible = false;
			// 
			// progressBar1
			// 
			this.progressBar1.Location = new System.Drawing.Point(19, 273);
			this.progressBar1.Name = "progressBar1";
			this.progressBar1.Size = new System.Drawing.Size(872, 63);
			this.progressBar1.TabIndex = 5;
			this.progressBar1.Visible = false;
			// 
			// GUI
			// 
			this.AcceptButton = this.BtnSend;
			this.AutoSize = true;
			this.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
			this.AutoValidate = System.Windows.Forms.AutoValidate.Disable;
			this.CancelButton = this.BtnLeave;
			this.CausesValidation = false;
			this.ClientSize = new System.Drawing.Size(916, 367);
			this.ControlBox = false;
			this.Controls.Add(this.progressBar1);
			this.Controls.Add(this.tableLayoutPanel1);
			this.Controls.Add(this.textBox1);
			this.Cursor = System.Windows.Forms.Cursors.Arrow;
			this.ImeMode = System.Windows.Forms.ImeMode.On;
			this.MaximizeBox = false;
			this.MinimizeBox = false;
			this.Name = "GUI";
			this.WindowState = System.Windows.Forms.FormWindowState.Maximized;
			this.tableLayoutPanel1.ResumeLayout(false);
			this.tableLayoutPanel1.PerformLayout();
			this.ResumeLayout(false);
			this.PerformLayout();

		}

		#endregion
		public void GUI_Activated(Object sender, EventArgs e)
		{
			GameFlow.windowActivated();
		}

		public void GUI_Deactivate(Object sender, EventArgs e)
		{
			GameFlow.windowDeactivated();
		}

		public void startWaitCursor()
		{
			this.Invoke(new waitCursorStartHandler(this.startCursor));
		}

		public void stopWaitCursor()
		{
			this.Invoke(new waitCursorStopHandler(this.stopCursor));
		}

		private void startCursor()
		{
			UseWaitCursor = true;
			Cursor = Cursors.WaitCursor;
		}

		private void stopCursor()
		{
			UseWaitCursor = false;
			Cursor = Cursors.Arrow;
		}

		private void getInput()
		{
			this.AcceptButton = null;
			this.CancelButton = null;
			if (defaultText == null)
				defaultText = "";
			if (pwd)
				this.textBox1.PasswordChar = '*';
			this.textBox1.Text = defaultText;
			textBox1.Visible = true;
			textBox1.Focus();
		}

		private void textBox1_TextChanged(object sender, EventArgs e)
		{

		}

		private void textBox1_KeyDown(object sender, KeyEventArgs e)
		{
			if (e.KeyData == Keys.Enter || e.KeyData == Keys.Escape) {
				this.AcceptButton = BtnSend;
				this.CancelButton = BtnLeave;
				input = (e.KeyData == Keys.Enter) ? textBox1.Text : "";
				textBox1.PasswordChar = '\0';
				textBox1.Clear();
				textBox1.Visible = false;
				// Give the focus back to the game window itself, as switching away and back does, so the
				// keyboard is read again straight after a text box (such as the password on logging in).
				this.ActiveControl = null;
				this.Activate();
				this.Focus();
				defaultText = "";
				pressedEnter = true;
			} else
				e.Handled = false;
		}

		private void showChat()
		{
			inChat = true;
			TxtHistory.Visible = true;
			BtnSend.Visible = true;
			TxtChat.Visible = true;
			BtnLeave.Visible = true;
			lstWho.Visible = true;
			Text = chatTitle;
			TxtChat.Focus();
		}

		private void hideChat()
		{
			if (!TxtChat.Visible)
				return;
			inChat = false;
			TxtHistory.Visible = false;
			BtnSend.Visible = false;
			TxtChat.Visible = false;
			BtnLeave.Visible = false;
			lstWho.Items.Clear();
			lstWho.Visible = false;
			Text = Name;
			Focus();
			Common.repop();
			try { SapiSpeech.disableJAWSHook(); } catch (MissingMethodException) { }
		}

		public void startChat(String caption)
		{
			chatTitle = caption;
			textBox1.Invoke(new getInputHandler(this.showChat));
		}
		public void leaveChat()
		{
			textBox1.Invoke(new getInputHandler(this.hideChat));
		}

		/// <summary>
		/// Gets input from the user.
		/// </summary>
		/// <param name="password">True if the user is entering a password, false otherwise</param>
		/// <returns>The string entered, empty or null if nothing was entered</returns>
		public String receiveInput(String defaultText, bool password)
		{
			this.defaultText = defaultText;
			pwd = password;
			SapiSpeech.enableJAWSHook();
			pressedEnter = false;
			DXInput.releaseKeyboard();

			textBox1.Invoke(new getInputHandler(this.getInput));
			while (!pressedEnter) {
				Application.DoEvents();
				Thread.Sleep(10);
			}
			try { SapiSpeech.disableJAWSHook(); } catch (MissingMethodException) { }
			// Wait (up to a second) for the window to have the keyboard again before going back to the menus.
			for (int i = 0; i < 20 && !DXInput.updateKeyboardState(); i++)
				Thread.Sleep(50);
			while (DXInput.isKeyHeldDown(Key.Escape))
				Thread.Sleep(5);
			return input;
		}

		public String receiveInput()
		{
			return receiveInput("", false);
		}

		public void addToHistory(String message)
		{
			if (!inChat)
				return;
			history = message;
			TxtHistory.Invoke(new getInputHandler(this.addToHistoryBox));
			history = null;
		}
		private void addToHistoryBox()
		{
			TxtHistory.AppendText(history + Environment.NewLine);
		}
		private void GUI_FormClosing(Object sender, FormClosingEventArgs e)
		{
			Common.shutdown();
		}

		private void BtnSend_Click(object sender, EventArgs e)
		{
			Client.sendPublicChatMessage(TxtChat.Text);
			addToHistory("You say " + TxtChat.Text);
			TxtChat.Clear();
		}

		private void BtnLeave_Click(object sender, EventArgs e)
		{
			while (DXInput.isKeyHeldDown(Key.Escape))
				Thread.Sleep(5);
			hideChat();
			Client.sendCommand(CSCommon.cmd_leaveChatRoom);
		}

		public void copyMessage()
		{
			textBox1.Invoke(new getInputHandler(this.copyToClipboard));
		}

		private void copyToClipboard()
		{
			Clipboard.SetText(Client.getCurrentMessage());
		}

		private void commitMembers(ChatRoomMember[] members)
		{
			lstWho.Items.Clear();
			foreach (ChatRoomMember member in members)
				lstWho.Items.Add(member);
			lstWho.SelectedIndex = 0;
		}

		private void addMember(ChatRoomMember member)
		{
			lstWho.Items.Add(member);
		}

		private void removeMember(ChatRoomMember member)
		{
			lstWho.Items.Remove(member);
		}

		public void commit(ChatRoomMember[] members)
		{
			lstWho.Invoke(new commitMembersHandler(this.commitMembers), members);
		}

		public void add(ChatRoomMember member)
		{
			lstWho.Invoke(new addMemberHandler(this.addMember), member);
		}

		public void remove(ChatRoomMember member)
		{
			lstWho.Invoke(new removeMemberHandler(this.removeMember), member);
		}

	}
}
