import React from 'react';
import styles from './LoadingMessage.css';

const messages = [
  'Loading humorous message... Please Wait',
  'I could\'ve been a cron job',
  'I could\'ve been faster in Python',
];

let message = null;

function LoadingMessage() {
  if (!message) {
    const index = Math.floor(Math.random() * messages.length);
    message = messages[index];
  }

  return (
    <div className={styles.loadingMessage}>
      {message}
    </div>
  );
}

export default LoadingMessage;
